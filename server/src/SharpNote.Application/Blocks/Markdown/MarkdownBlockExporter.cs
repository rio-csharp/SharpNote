using System.Text;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Markdown;

public static class MarkdownBlockExporter
{
    private sealed record BlockNode(Block Block, List<BlockNode> Children);

    public static string Export(IReadOnlyList<Block> blocks)
    {
        if (blocks.Count == 0)
        {
            return string.Empty;
        }

        var roots = BuildTree(blocks);
        return RenderSequence(roots);
    }

    private static List<BlockNode> BuildTree(IReadOnlyList<Block> blocks)
    {
        var nodes = blocks.ToDictionary(block => block.Id, block => new BlockNode(block, []));
        var roots = new List<BlockNode>();

        foreach (var block in blocks)
        {
            var node = nodes[block.Id];
            if (block.ParentBlockId is { } parentId && nodes.TryGetValue(parentId, out var parent))
            {
                parent.Children.Add(node);
            }
            else
            {
                roots.Add(node);
            }
        }

        SortNodes(roots);
        return roots;
    }

    private static void SortNodes(List<BlockNode> nodes)
    {
        nodes.Sort((a, b) => Block.CompareOrder(a.Block, b.Block));

        foreach (var node in nodes)
        {
            if (node.Children.Count > 0)
            {
                SortNodes(node.Children);
            }
        }
    }

    private static string RenderSequence(IReadOnlyList<BlockNode> nodes)
    {
        var sections = new List<string>();
        var i = 0;
        var orderedDelimiterToggle = false;

        while (i < nodes.Count)
        {
            var node = nodes[i];
            if (IsListType(node.Block.Type))
            {
                var listType = node.Block.Type;
                var listLines = new List<string>();
                var counter = 1;
                var orderedDelimiter = orderedDelimiterToggle ? ')' : '.';

                while (i < nodes.Count && nodes[i].Block.Type == listType)
                {
                    var itemNode = nodes[i];
                    var payload = BlockPayloadSerializer.Deserialize(itemNode.Block.Type, itemNode.Block.ContentJson);
                    if (payload is NumberedListPayload { Start: { } explicitStart } && listLines.Count > 0 && explicitStart != counter)
                    {
                        sections.Add(string.Join('\n', listLines));
                        listLines.Clear();
                        orderedDelimiterToggle = !orderedDelimiterToggle;
                        orderedDelimiter = orderedDelimiterToggle ? ')' : '.';
                        counter = explicitStart;
                    }

                    listLines.Add(RenderListItem(itemNode, payload, ref counter, orderedDelimiter));
                    i++;
                }

                if (listLines.Count > 0)
                {
                    sections.Add(string.Join('\n', listLines));
                }

                continue;
            }

            sections.Add(RenderNode(node));
            i++;
        }

        return string.Join("\n\n", sections);
    }

    private static string RenderNode(BlockNode node) =>
        BlockPayloadSerializer.Deserialize(node.Block.Type, node.Block.ContentJson) switch
        {
            ParagraphPayload paragraph => RenderParagraph(paragraph.Spans),
            HeadingPayload heading => RenderHeading(heading),
            QuotePayload quote => RenderQuote(quote, node.Children),
            CalloutPayload callout => RenderCallout(callout, node.Children),
            TogglePayload toggle => RenderToggle(toggle, node.Children),
            CodePayload code => RenderCode(code),
            DividerPayload => "---",
            TablePayload table => RenderTable(table),
            ImagePayload image => RenderImage(image),
            AudioPayload audio => RenderAudio(audio),
            MathPayload math => RenderMath(math),
            FootnotePayload footnote => RenderFootnote(footnote, node.Children),
            _ => string.Empty,
        };

    private static string RenderParagraph(Spans spans) =>
        MarkdownInlineRenderer.EscapeParagraphLineStarts(MarkdownInlineRenderer.RenderSpans(spans, InlineRenderContext.Paragraph));

    private static string RenderHeading(HeadingPayload payload)
    {
        var text = MarkdownInlineRenderer.RenderSpans(payload.Spans, InlineRenderContext.SingleLine);
        if (text.EndsWith('#'))
        {
            var lastNonHash = text.Length - 1;
            while (lastNonHash >= 0 && text[lastNonHash] == '#')
            {
                lastNonHash--;
            }

            if (lastNonHash < 0 || text[lastNonHash] == ' ')
            {
                text = text[..(lastNonHash + 1)] + "\\" + text[(lastNonHash + 1)..];
            }
        }

        return $"{new string('#', payload.Level)} {text}";
    }

    private static string RenderQuote(QuotePayload payload, IReadOnlyList<BlockNode> children)
    {
        var inner = BuildContainerBody(payload.Spans, children);
        return PrefixLines(inner, "> ");
    }

    private static string RenderCallout(CalloutPayload payload, IReadOnlyList<BlockNode> children)
    {
        var tag = payload.Variant switch
        {
            CalloutVariant.Tip => "TIP",
            CalloutVariant.Important => "IMPORTANT",
            CalloutVariant.Warning => "WARNING",
            CalloutVariant.Caution => "CAUTION",
            _ => "NOTE",
        };

        var inner = BuildContainerBody(payload.Spans, children);
        var content = string.IsNullOrEmpty(inner) ? $"[!{tag}]" : $"[!{tag}]\n{inner}";
        return PrefixLines(content, "> ");
    }

    private static string RenderToggle(TogglePayload payload, IReadOnlyList<BlockNode> children)
    {
        var summary = MarkdownInlineRenderer.RenderSpans(payload.Spans, InlineRenderContext.SingleLine);
        var builder = new StringBuilder();
        builder.Append("<details>\n<summary>").Append(summary).Append("</summary>");
        if (children.Count > 0)
        {
            builder.Append("\n\n").Append(RenderSequence(children));
        }

        builder.Append("\n\n</details>");
        return builder.ToString();
    }

    private static string RenderListItem(BlockNode node, BlockPayload payload, ref int counter, char orderedDelimiter)
    {
        string prefix;
        string indent;
        Spans spans;

        switch (payload)
        {
            case BulletedListPayload bullet:
                prefix = "- ";
                indent = "  ";
                spans = bullet.Spans;
                break;
            case NumberedListPayload numbered:
                if (numbered.Start is { } start)
                {
                    counter = start;
                }

                prefix = $"{counter}{orderedDelimiter} ";
                indent = new string(' ', prefix.Length);
                counter++;
                spans = numbered.Spans;
                break;
            case TodoPayload todo:
                prefix = todo.Checked ? "- [x] " : "- [ ] ";
                indent = "  ";
                spans = todo.Spans;
                break;
            default:
                prefix = "- ";
                indent = "  ";
                spans = Spans.Empty;
                break;
        }

        var firstText = RenderParagraph(spans);
        var builder = new StringBuilder();
        builder.Append(prefix).Append(firstText.Replace("\n", "\n" + indent, StringComparison.Ordinal));

        if (node.Children.Count > 0)
        {
            var nested = RenderSequence(node.Children);
            var separator = IsListType(node.Children[0].Block.Type) ? "\n" : "\n\n";
            builder.Append(separator).Append(PrefixLines(nested, indent));
        }

        return builder.ToString();
    }

    private static string RenderCode(CodePayload payload)
    {
        var hasBacktickInHeader =
            payload.Language.Contains('`', StringComparison.Ordinal) || (payload.Caption?.Contains('`', StringComparison.Ordinal) ?? false);
        var fenceChar = hasBacktickInHeader ? '~' : '`';
        var fenceLength = Math.Max(3, MarkdownInlineRenderer.MaxConsecutiveChar(payload.Code, fenceChar) + 1);
        var fence = new string(fenceChar, fenceLength);

        var language = payload.Language;
        var header = payload.Caption is not null
            ? $"{fence}{language} title=\"{EscapeCodeCaption(payload.Caption)}\""
            : $"{fence}{language}";

        return $"{header}\n{payload.Code}\n{fence}";
    }

    private static string EscapeCodeCaption(string caption) =>
        caption
            .Replace("\\", "\\\\\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\\\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    private static string RenderTable(TablePayload payload)
    {
        var lines = new List<string>();
        var columnCount = payload.Alignments.Count;

        var headerCells = payload.Header ?? Enumerable.Repeat(Spans.Empty, columnCount).ToList();
        lines.Add("| " + string.Join(" | ", headerCells.Select(RenderTableCell)) + " |");

        var separator = payload.Alignments.Select(alignment =>
            alignment switch
            {
                TableColumnAlignment.Left => ":---",
                TableColumnAlignment.Center => ":---:",
                TableColumnAlignment.Right => "---:",
                _ => "---",
            }
        );
        lines.Add("| " + string.Join(" | ", separator) + " |");

        foreach (var row in payload.Rows)
        {
            lines.Add("| " + string.Join(" | ", row.Select(RenderTableCell)) + " |");
        }

        return string.Join('\n', lines);
    }

    private static string RenderTableCell(Spans spans) => MarkdownInlineRenderer.RenderSpans(spans, InlineRenderContext.TableCell);

    private static string RenderImage(ImagePayload payload)
    {
        var alt = MarkdownInlineRenderer.EscapeInlineText(payload.Alt ?? string.Empty);
        var destination = MarkdownInlineRenderer.FormatDestinationUrl(payload.Url);
        return payload.Caption is not null
            ? $"![{alt}]({destination} \"{payload.Caption.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\")"
            : $"![{alt}]({destination})";
    }

    private static string RenderAudio(AudioPayload payload)
    {
        var label = MarkdownInlineRenderer.EscapeInlineText(payload.Title ?? payload.Caption ?? "Audio");
        var destination = MarkdownInlineRenderer.FormatDestinationUrl(payload.Url);
        return $"[{label}]({destination})";
    }

    private static string RenderMath(MathPayload payload)
    {
        var hasClosingDollarLine = payload.Expression.Split('\n').Any(line => line.Trim().StartsWith("$$", StringComparison.Ordinal));
        if (hasClosingDollarLine)
        {
            var fenceLength = Math.Max(3, MarkdownInlineRenderer.MaxConsecutiveChar(payload.Expression, '`') + 1);
            var fence = new string('`', fenceLength);
            return $"{fence}math\n{payload.Expression}\n{fence}";
        }

        return $"$$\n{payload.Expression}\n$$";
    }

    private static string RenderFootnote(FootnotePayload payload, IReadOnlyList<BlockNode> children)
    {
        var first = RenderParagraph(payload.Spans);
        var builder = new StringBuilder();
        builder.Append("[^").Append(payload.Identifier).Append("]: ").Append(first);

        if (children.Count > 0)
        {
            var nested = RenderSequence(children);
            builder.Append("\n\n").Append(PrefixLines(nested, "    "));
        }

        return builder.ToString();
    }

    private static string BuildContainerBody(Spans spans, IReadOnlyList<BlockNode> children)
    {
        var parts = new List<string>();
        var ownText = RenderParagraph(spans);
        if (!string.IsNullOrEmpty(ownText))
        {
            parts.Add(ownText);
        }

        if (children.Count > 0)
        {
            parts.Add(RenderSequence(children));
        }

        return string.Join("\n\n", parts);
    }

    private static string PrefixLines(string text, string prefix)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = lines[i].Length == 0 ? prefix.TrimEnd() : prefix + lines[i];
        }

        return string.Join('\n', lines);
    }

    private static bool IsListType(string type) => type is BlockTypes.BulletedList or BlockTypes.NumberedList or BlockTypes.Todo;
}
