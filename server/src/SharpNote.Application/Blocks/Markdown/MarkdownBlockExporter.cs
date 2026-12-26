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
        nodes.Sort(
            (a, b) =>
            {
                var cmp = string.CompareOrdinal(a.Block.SortKey, b.Block.SortKey);
                return cmp != 0 ? cmp : a.Block.Id.CompareTo(b.Block.Id);
            }
        );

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
                    if (listType == BlockTypes.NumberedList && listLines.Count > 0)
                    {
                        var numbered = (NumberedListPayload)
                            BlockPayloadSerializer.Deserialize(itemNode.Block.Type, itemNode.Block.ContentJson);
                        if (numbered.Start is { } explicitStart && explicitStart != counter)
                        {
                            sections.Add(string.Join('\n', listLines));
                            listLines.Clear();
                            orderedDelimiterToggle = !orderedDelimiterToggle;
                            orderedDelimiter = orderedDelimiterToggle ? ')' : '.';
                            counter = explicitStart;
                        }
                    }

                    listLines.Add(RenderListItem(itemNode, ref counter, orderedDelimiter));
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

    private static string RenderNode(BlockNode node)
    {
        var payload = BlockPayloadSerializer.Deserialize(node.Block.Type, node.Block.ContentJson);

        return node.Block.Type switch
        {
            BlockTypes.Paragraph => RenderParagraph(((ParagraphPayload)payload).Spans),
            BlockTypes.Heading => RenderHeading((HeadingPayload)payload),
            BlockTypes.Quote => RenderQuote((QuotePayload)payload, node.Children),
            BlockTypes.Callout => RenderCallout((CalloutPayload)payload, node.Children),
            BlockTypes.Toggle => RenderToggle((TogglePayload)payload, node.Children),
            BlockTypes.Code => RenderCode((CodePayload)payload),
            BlockTypes.Divider => "---",
            BlockTypes.Table => RenderTable((TablePayload)payload),
            BlockTypes.Image => RenderImage((ImagePayload)payload),
            BlockTypes.Audio => RenderAudio((AudioPayload)payload),
            BlockTypes.Math => RenderMath((MathPayload)payload),
            BlockTypes.Footnote => RenderFootnote((FootnotePayload)payload, node.Children),
            _ => string.Empty,
        };
    }

    private static string RenderParagraph(Spans spans) => EscapeParagraphLineStarts(RenderSpans(spans, useHtmlBreaksForBlankLines: true));

    private static string RenderHeading(HeadingPayload payload)
    {
        var text = RenderSpans(payload.Spans, useBrForNewlines: true);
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
        var summary = RenderSpans(payload.Spans, useBrForNewlines: true);
        var builder = new StringBuilder();
        builder.Append("<details>\n<summary>").Append(summary).Append("</summary>");
        if (children.Count > 0)
        {
            builder.Append("\n\n").Append(RenderSequence(children));
        }
        builder.Append("\n\n</details>");
        return builder.ToString();
    }

    private static string RenderListItem(BlockNode node, ref int counter, char orderedDelimiter)
    {
        var payload = BlockPayloadSerializer.Deserialize(node.Block.Type, node.Block.ContentJson);
        string prefix;
        string indent;
        Spans spans;

        switch (node.Block.Type)
        {
            case BlockTypes.BulletedList:
                prefix = "- ";
                indent = "  ";
                spans = ((BulletedListPayload)payload).Spans;
                break;
            case BlockTypes.NumberedList:
                var numbered = (NumberedListPayload)payload;
                if (numbered.Start is { } start)
                {
                    counter = start;
                }
                prefix = $"{counter}{orderedDelimiter} ";
                indent = new string(' ', prefix.Length);
                counter++;
                spans = numbered.Spans;
                break;
            case BlockTypes.Todo:
                var todo = (TodoPayload)payload;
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
        var fenceLength = Math.Max(3, MaxConsecutiveChar(payload.Code, fenceChar) + 1);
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

    private static string RenderTableCell(Spans spans) => RenderSpans(spans, inTableCell: true, useBrForNewlines: true);

    private static string RenderImage(ImagePayload payload)
    {
        var alt = EscapeMarkdownInlineText(payload.Alt ?? string.Empty);
        var destination = FormatDestinationUrl(payload.Url);
        return payload.Caption is not null
            ? $"![{alt}]({destination} \"{payload.Caption.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\")"
            : $"![{alt}]({destination})";
    }

    private static string RenderAudio(AudioPayload payload)
    {
        var label = EscapeMarkdownInlineText(payload.Title ?? payload.Caption ?? "Audio");
        var destination = FormatDestinationUrl(payload.Url);
        return $"[{label}]({destination})";
    }

    private static string RenderMath(MathPayload payload)
    {
        var hasClosingDollarLine = payload.Expression.Split('\n').Any(line => line.Trim().StartsWith("$$", StringComparison.Ordinal));
        if (hasClosingDollarLine)
        {
            var fenceLength = Math.Max(3, MaxConsecutiveChar(payload.Expression, '`') + 1);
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

    private static string RenderSpans(
        Spans spans,
        bool inTableCell = false,
        bool useBrForNewlines = false,
        bool useHtmlBreaksForBlankLines = false
    )
    {
        if (spans.Items.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var span in spans.Items)
        {
            builder.Append(RenderSpan(span, inTableCell, useBrForNewlines, useHtmlBreaksForBlankLines));
        }

        return builder.ToString();
    }

    private static string RenderSpan(
        TextSpan span,
        bool inTableCell = false,
        bool useBrForNewlines = false,
        bool useHtmlBreaksForBlankLines = false
    )
    {
        var footnoteRef = span.Marks.FirstOrDefault(m => m.Kind == MarkKinds.FootnoteRef);
        if (footnoteRef?.FootnoteId is not null)
        {
            return $"[^{footnoteRef.FootnoteId}]";
        }

        var audioButton = span.Marks.FirstOrDefault(m => m.Kind == MarkKinds.AudioButton);
        if (audioButton?.Href is not null)
        {
            return $"[🔊]({FormatDestinationUrl(audioButton.Href)})";
        }

        var hasCode = span.Marks.Any(m => m.Kind == MarkKinds.Code);
        var hasMath = span.Marks.Any(m => m.Kind == MarkKinds.Math);

        string text;
        if (hasCode)
        {
            var codeText = inTableCell ? span.Text.Replace("|", "\\|", StringComparison.Ordinal) : span.Text;
            var ticks = MaxConsecutiveChar(codeText, '`') + 1;
            var fence = new string('`', ticks);
            var needsPadding = codeText.StartsWith('`') || codeText.EndsWith('`');
            text = needsPadding ? $"{fence} {codeText} {fence}" : $"{fence}{codeText}{fence}";
        }
        else if (hasMath)
        {
            var mathText = inTableCell ? span.Text.Replace("|", "\\|", StringComparison.Ordinal) : span.Text;
            text = $"${mathText}$";
        }
        else
        {
            var escaped = EscapeMarkdownInlineText(span.Text);
            if (useBrForNewlines)
            {
                text = escaped.Replace("\n", "<br>", StringComparison.Ordinal);
            }
            else if (useHtmlBreaksForBlankLines && HasAdjacentOrEdgeNewlines(escaped))
            {
                text = escaped.Replace("\n", "<br>", StringComparison.Ordinal);
            }
            else
            {
                text = escaped.Replace("\n", "  \n", StringComparison.Ordinal);
            }
        }

        var hasEdgeWhitespace =
            !hasCode && !hasMath && span.Text.Length > 0 && (char.IsWhiteSpace(span.Text[0]) || char.IsWhiteSpace(span.Text[^1]));

        if (span.Marks.Any(m => m.Kind == MarkKinds.Kbd))
        {
            text = $"<kbd>{text}</kbd>";
        }
        if (span.Marks.Any(m => m.Kind == MarkKinds.Sup))
        {
            text = $"<sup>{text}</sup>";
        }
        if (span.Marks.Any(m => m.Kind == MarkKinds.Sub))
        {
            text = $"<sub>{text}</sub>";
        }
        if (span.Marks.Any(m => m.Kind == MarkKinds.Underline))
        {
            text = $"<u>{text}</u>";
        }
        if (span.Marks.Any(m => m.Kind == MarkKinds.Strike))
        {
            text = hasEdgeWhitespace ? $"<del>{text}</del>" : $"~~{text}~~";
        }
        if (span.Marks.Any(m => m.Kind == MarkKinds.Italic))
        {
            text = hasEdgeWhitespace ? $"<em>{text}</em>" : $"*{text}*";
        }
        if (span.Marks.Any(m => m.Kind == MarkKinds.Bold))
        {
            text = hasEdgeWhitespace ? $"<strong>{text}</strong>" : $"**{text}**";
        }

        var link = span.Marks.FirstOrDefault(m => m.Kind == MarkKinds.Link);
        if (link?.Href is not null)
        {
            text = $"[{text}]({FormatDestinationUrl(link.Href)})";
        }

        return text;
    }

    private static string FormatDestinationUrl(string url)
    {
        if (url.Any(ch => ch is '(' or ')' or '<' or '>' || char.IsWhiteSpace(ch)))
        {
            var safe = url.Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal);
            return $"<{safe}>";
        }

        return url;
    }

    private static bool HasAdjacentOrEdgeNewlines(string text) =>
        text.StartsWith('\n') || text.EndsWith('\n') || text.Contains("\n\n", StringComparison.Ordinal);

    private static int MaxConsecutiveChar(string text, char target)
    {
        var max = 0;
        var current = 0;
        foreach (var ch in text)
        {
            if (ch == target)
            {
                current++;
                if (current > max)
                {
                    max = current;
                }
            }
            else
            {
                current = 0;
            }
        }

        return max;
    }

    private static string EscapeMarkdownInlineText(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            var isAutoLinkColon = ch == ':' && i + 2 < text.Length && text[i + 1] == '/' && text[i + 2] == '/';
            var isWwwAutoLinkDot =
                ch == '.'
                && i >= 3
                && text.AsSpan(i - 3, 3).Equals("www", StringComparison.OrdinalIgnoreCase)
                && (i == 3 || !char.IsLetterOrDigit(text[i - 4]));

            if (
                ch is '\\' or '`' or '*' or '_' or '~' or '^' or '$' or '[' or ']' or '<' or '>' or '@' or '&' or '|'
                || isAutoLinkColon
                || isWwwAutoLinkDot
            )
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    private static string EscapeParagraphLineStarts(string rendered)
    {
        if (string.IsNullOrEmpty(rendered))
        {
            return rendered;
        }

        var lines = rendered.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var leadingSpaces = 0;
            while (leadingSpaces < line.Length && leadingSpaces < 3 && line[leadingSpaces] == ' ')
            {
                leadingSpaces++;
            }

            if (leadingSpaces >= line.Length)
            {
                continue;
            }

            if (line[leadingSpaces] is '#' or '-' or '+' or '=')
            {
                lines[i] = string.Concat(line.AsSpan(0, leadingSpaces), "\\", line.AsSpan(leadingSpaces));
                continue;
            }

            var digitEnd = leadingSpaces;
            while (digitEnd < line.Length && char.IsAsciiDigit(line[digitEnd]))
            {
                digitEnd++;
            }

            if (digitEnd > leadingSpaces && digitEnd < line.Length && line[digitEnd] is '.' or ')')
            {
                lines[i] = string.Concat(line.AsSpan(0, digitEnd), "\\", line.AsSpan(digitEnd));
            }
        }

        return string.Join('\n', lines);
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
