using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.Alerts;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Blocks;
using DomainBlock = SharpNote.Domain.Blocks.Block;
using MdBlock = Markdig.Syntax.Block;

namespace SharpNote.Application.Blocks.Markdown;

public static partial class MarkdownBlockImporter
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseTaskLists()
        .UseEmphasisExtras()
        .UseMathematics()
        .UseFootnotes()
        .UseAlertBlocks()
        .UseAutoLinks()
        .Build();

    public static Result<IReadOnlyList<ParsedMarkdownBlock>> Parse(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return Result.Success<IReadOnlyList<ParsedMarkdownBlock>>([]);
        }

        var normalized = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var document = Markdig.Markdown.Parse(normalized, Pipeline);
        Error? validationError = null;
        var parsed = ConvertBlockSequence(document, depth: 1, ref validationError);
        if (validationError is not null)
        {
            return validationError;
        }

        if (FindContentSizeError(parsed) is { } sizeError)
        {
            return sizeError;
        }

        return Result.Success<IReadOnlyList<ParsedMarkdownBlock>>(parsed);
    }

    private static Error? FindContentSizeError(IReadOnlyList<ParsedMarkdownBlock> blocks)
    {
        foreach (var block in blocks)
        {
            if (block.ContentJson.Length > DomainBlock.MaxContentJsonLength)
            {
                return BlockErrors.InvalidPayload($"Block content cannot exceed {DomainBlock.MaxContentJsonLength} characters.");
            }

            if (block.Children.Count > 0 && FindContentSizeError(block.Children) is { } childError)
            {
                return childError;
            }
        }

        return null;
    }

    private static List<ParsedMarkdownBlock> ConvertBlockSequence(IEnumerable<MdBlock> blocks, int depth, ref Error? validationError)
    {
        var list = blocks.ToList();
        var detailsMatches = BuildDetailsMatchMap(list);
        var result = new List<ParsedMarkdownBlock>();

        for (var i = 0; i < list.Count && validationError is null; i++)
        {
            var block = list[i];

            if (block is HtmlBlock && TryConvertDetailsBlock(list, detailsMatches, ref i, depth, ref validationError, out var toggleBlocks))
            {
                result.AddRange(toggleBlocks);
                continue;
            }

            ConvertBlock(block, depth, result, ref validationError);
        }

        return result;
    }

    private static Dictionary<int, int> BuildDetailsMatchMap(List<MdBlock> siblings)
    {
        var matches = new Dictionary<int, int>();
        var openStack = new Stack<int>();

        for (var i = 0; i < siblings.Count; i++)
        {
            if (siblings[i] is not HtmlBlock candidate)
            {
                continue;
            }

            var html = ExtractLines(candidate).Trim();
            if (DetailsFullRegex().IsMatch(html))
            {
                continue;
            }

            if (DetailsOpenRegex().IsMatch(html))
            {
                openStack.Push(i);
            }
            else if (DetailsCloseRegex().IsMatch(html) && openStack.Count > 0)
            {
                matches[openStack.Pop()] = i;
            }
        }

        return matches;
    }

    private static void ConvertBlock(MdBlock block, int depth, List<ParsedMarkdownBlock> output, ref Error? validationError)
    {
        switch (block)
        {
            case HeadingBlock heading:
                var level = Math.Clamp(heading.Level, 1, 6);
                var headingSpans = ConvertInlines(heading.Inline);
                output.Add(Make(BlockTypes.Heading, new HeadingPayload(level, headingSpans)));
                break;

            case ParagraphBlock paragraph:
                if (TryExtractStandaloneImage(paragraph.Inline, out var imagePayload))
                {
                    output.Add(Make(BlockTypes.Image, imagePayload!));
                }
                else
                {
                    output.Add(Make(BlockTypes.Paragraph, new ParagraphPayload(ConvertParagraphInlines(paragraph))));
                }
                break;

            case AlertBlock alert:
                ConvertContainerWithFirstParagraph(
                    alert,
                    depth,
                    firstSpans => Make(BlockTypes.Callout, new CalloutPayload(MapAlertKind(alert.Kind.ToString()), firstSpans)),
                    output,
                    ref validationError
                );
                break;

            case QuoteBlock quote:
                ConvertContainerWithFirstParagraph(
                    quote,
                    depth,
                    firstSpans => Make(BlockTypes.Quote, new QuotePayload(firstSpans)),
                    output,
                    ref validationError
                );
                break;

            case ListBlock listBlock:
                ConvertList(listBlock, depth, output, ref validationError);
                break;

            case MathBlock mathBlock:
                output.Add(Make(BlockTypes.Math, new MathPayload(ExtractLines(mathBlock))));
                break;

            case FencedCodeBlock fencedCode:
                var rawInfo = (fencedCode.Info ?? string.Empty).Trim();
                var rawArgs = fencedCode.Arguments;
                var fullHeader = string.IsNullOrWhiteSpace(rawArgs) ? rawInfo : $"{rawInfo} {rawArgs}".Trim();
                string language;
                string? caption;
                if (fullHeader.StartsWith("title=\"", StringComparison.OrdinalIgnoreCase))
                {
                    language = string.Empty;
                    caption = ExtractCodeCaption(fullHeader);
                }
                else
                {
                    language = rawInfo;
                    caption = ExtractCodeCaption(rawArgs);
                }
                if (language.Length > BlockPayloadSerializer.MaxLanguageLength)
                {
                    language = language[..BlockPayloadSerializer.MaxLanguageLength];
                }
                if (caption is null && string.Equals(language, "math", StringComparison.OrdinalIgnoreCase))
                {
                    output.Add(Make(BlockTypes.Math, new MathPayload(ExtractLines(fencedCode))));
                }
                else
                {
                    output.Add(Make(BlockTypes.Code, new CodePayload(ExtractLines(fencedCode), language, caption)));
                }
                break;

            case CodeBlock indentedCode:
                output.Add(Make(BlockTypes.Code, new CodePayload(ExtractLines(indentedCode), string.Empty)));
                break;

            case ThematicBreakBlock:
                output.Add(Make(BlockTypes.Divider, new DividerPayload()));
                break;

            case Table table:
                if (TryConvertTable(table, out var tableBlock, out var tableError))
                {
                    output.Add(tableBlock!);
                }
                else if (tableError is not null)
                {
                    validationError = tableError;
                }
                break;

            case FootnoteGroup footnoteGroup:
                foreach (var child in footnoteGroup)
                {
                    if (validationError is not null)
                    {
                        break;
                    }

                    if (child is Footnote footnote)
                    {
                        ConvertFootnote(footnote, depth, output, ref validationError);
                    }
                }
                break;

            case HtmlBlock html:
                var rawHtml = ExtractLines(html).TrimEnd('\n');
                if (!string.IsNullOrWhiteSpace(rawHtml))
                {
                    output.Add(Make(BlockTypes.Code, new CodePayload(rawHtml, "html")));
                }
                break;

            case LinkReferenceDefinitionGroup:
                break;

            case ContainerBlock container:
                output.AddRange(ConvertBlockSequence(container, depth, ref validationError));
                break;
        }
    }

    private static void ConvertContainerWithFirstParagraph(
        ContainerBlock container,
        int depth,
        Func<Spans, ParsedMarkdownBlock> createParent,
        List<ParsedMarkdownBlock> output,
        ref Error? validationError
    )
    {
        var rawChildren = container.ToList();
        var firstSpans = Spans.Empty;
        var startIndex = 0;

        if (rawChildren.Count > 0 && rawChildren[0] is ParagraphBlock firstParagraph)
        {
            firstSpans = ConvertParagraphInlines(firstParagraph);
            startIndex = 1;
        }

        var remaining = rawChildren.Skip(startIndex);
        if (depth >= DomainBlock.MaxDepth)
        {
            output.Add(createParent(firstSpans));
            output.AddRange(ConvertBlockSequence(remaining, depth, ref validationError));
            return;
        }

        var children = ConvertBlockSequence(remaining, depth + 1, ref validationError);
        var parent = createParent(firstSpans);
        output.Add(parent with { Children = children });
    }

    private static void ConvertList(ListBlock listBlock, int depth, List<ParsedMarkdownBlock> output, ref Error? validationError)
    {
        int? orderedStart = null;
        if (listBlock.IsOrdered && int.TryParse(listBlock.OrderedStart, out var parsedStart) && parsedStart > 1)
        {
            orderedStart = parsedStart;
        }

        var isFirst = true;
        foreach (var child in listBlock)
        {
            if (validationError is not null)
            {
                break;
            }

            if (child is not ListItemBlock item)
            {
                continue;
            }

            var itemBlocks = item.ToList();
            var itemSpans = Spans.Empty;
            var isTodo = false;
            var todoChecked = false;
            var startIndex = 0;

            if (itemBlocks.Count > 0 && itemBlocks[0] is ParagraphBlock firstParagraph)
            {
                (itemSpans, isTodo, todoChecked) = ConvertListItemInlines(firstParagraph.Inline);
                startIndex = 1;
            }

            ParsedMarkdownBlock created;
            if (isTodo)
            {
                created = Make(BlockTypes.Todo, new TodoPayload(todoChecked, itemSpans));
            }
            else if (listBlock.IsOrdered)
            {
                created = Make(BlockTypes.NumberedList, new NumberedListPayload(itemSpans, isFirst ? orderedStart : null));
            }
            else
            {
                created = Make(BlockTypes.BulletedList, new BulletedListPayload(itemSpans));
            }

            isFirst = false;

            var remaining = itemBlocks.Skip(startIndex);
            if (depth >= DomainBlock.MaxDepth)
            {
                output.Add(created);
                output.AddRange(ConvertBlockSequence(remaining, depth, ref validationError));
            }
            else
            {
                var nested = ConvertBlockSequence(remaining, depth + 1, ref validationError);
                output.Add(created with { Children = nested });
            }
        }
    }

    private static void ConvertFootnote(Footnote footnote, int depth, List<ParsedMarkdownBlock> output, ref Error? validationError)
    {
        var rawLabel = footnote.Label?.TrimStart('^');
        var label = string.IsNullOrWhiteSpace(rawLabel) ? footnote.Order.ToString() : rawLabel;
        if (!Mark.IsValidFootnoteId(label, out var normalizedId))
        {
            normalizedId = footnote.Order.ToString();
        }

        ConvertContainerWithFirstParagraph(
            footnote,
            depth,
            firstSpans => Make(BlockTypes.Footnote, new FootnotePayload(normalizedId, firstSpans)),
            output,
            ref validationError
        );
    }

    private static bool TryConvertDetailsBlock(
        List<MdBlock> siblings,
        Dictionary<int, int> detailsMatches,
        ref int index,
        int depth,
        ref Error? validationError,
        out List<ParsedMarkdownBlock> output
    )
    {
        output = [];
        var firstHtml = ExtractLines((HtmlBlock)siblings[index]).Trim();
        if (!DetailsOpenRegex().IsMatch(firstHtml))
        {
            return false;
        }

        if (DetailsFullRegex().Match(firstHtml) is { Success: true } fullMatch)
        {
            var inner = fullMatch.Groups["inner"].Value;
            if (!DetailsOpenRegex().IsMatch(inner))
            {
                output.AddRange(BuildToggleFromInnerHtml(inner, [], depth, ref validationError));
                return true;
            }
        }

        if (!detailsMatches.TryGetValue(index, out var closingIndex))
        {
            return false;
        }

        var headerRemainder = DetailsOpenRegex().Replace(firstHtml, string.Empty, 1);
        var innerBlocks = siblings.Skip(index + 1).Take(closingIndex - index - 1).ToList();
        output.AddRange(BuildToggleFromInnerHtml(headerRemainder, innerBlocks, depth, ref validationError));
        index = closingIndex;
        return true;
    }

    private static List<ParsedMarkdownBlock> BuildToggleFromInnerHtml(
        string headerHtml,
        List<MdBlock> innerBlocks,
        int depth,
        ref Error? validationError
    )
    {
        var summaryText = string.Empty;
        var extraMarkdown = headerHtml;

        var summaryMatch = SummaryRegex().Match(headerHtml);
        if (summaryMatch.Success)
        {
            summaryText = summaryMatch.Groups["summary"].Value.Trim();
            extraMarkdown = headerHtml[(summaryMatch.Index + summaryMatch.Length)..].Trim();
        }

        var summarySpans = string.IsNullOrEmpty(summaryText) ? Spans.Empty : ParseInlineMarkdown(summaryText);

        var children = new List<ParsedMarkdownBlock>();
        var nextDepth = Math.Min(depth + 1, DomainBlock.MaxDepth);

        if (!string.IsNullOrWhiteSpace(extraMarkdown))
        {
            var extraDoc = Markdig.Markdown.Parse(extraMarkdown, Pipeline);
            children.AddRange(ConvertBlockSequence(extraDoc, nextDepth, ref validationError));
        }

        if (innerBlocks.Count > 0 && validationError is null)
        {
            children.AddRange(ConvertBlockSequence(innerBlocks, nextDepth, ref validationError));
        }

        var toggle = Make(BlockTypes.Toggle, new TogglePayload(summarySpans));
        if (depth >= DomainBlock.MaxDepth)
        {
            var flat = new List<ParsedMarkdownBlock> { toggle };
            flat.AddRange(children);
            return flat;
        }

        return [toggle with { Children = children }];
    }

    private static bool TryConvertTable(Table table, out ParsedMarkdownBlock? result, out Error? error)
    {
        result = null;
        error = null;

        var columnCount = table.ColumnDefinitions.Count;
        if (columnCount == 0)
        {
            return false;
        }

        if (columnCount > BlockPayloadSerializer.MaxTableColumns)
        {
            error = BlockErrors.InvalidPayload($"Table cannot have more than {BlockPayloadSerializer.MaxTableColumns} columns.");
            return false;
        }

        var alignments = new List<TableColumnAlignment>(columnCount);
        for (var i = 0; i < columnCount; i++)
        {
            alignments.Add(
                table.ColumnDefinitions[i].Alignment switch
                {
                    TableColumnAlign.Left => TableColumnAlignment.Left,
                    TableColumnAlign.Center => TableColumnAlignment.Center,
                    TableColumnAlign.Right => TableColumnAlignment.Right,
                    _ => TableColumnAlignment.None,
                }
            );
        }

        IReadOnlyList<Spans>? header = null;
        var rows = new List<IReadOnlyList<Spans>>();

        foreach (var child in table)
        {
            if (child is not TableRow row)
            {
                continue;
            }

            var cells = new List<Spans>(columnCount);
            foreach (var cellObj in row)
            {
                if (cellObj is TableCell cell)
                {
                    if (cells.Count >= columnCount)
                    {
                        error = BlockErrors.InvalidPayload(
                            $"Table cannot have more than {BlockPayloadSerializer.MaxTableColumns} columns."
                        );
                        return false;
                    }

                    cells.Add(ConvertTableCell(cell));
                }
            }

            while (cells.Count < columnCount)
            {
                cells.Add(Spans.Empty);
            }

            if (row.IsHeader && header is null)
            {
                header = cells;
            }
            else
            {
                if (rows.Count >= BlockPayloadSerializer.MaxTableRows)
                {
                    error = BlockErrors.InvalidPayload($"Table cannot have more than {BlockPayloadSerializer.MaxTableRows} rows.");
                    return false;
                }

                rows.Add(cells);
            }
        }

        result = Make(BlockTypes.Table, new TablePayload(alignments, header, rows));
        return true;
    }

    private static Spans ConvertTableCell(TableCell cell)
    {
        var collected = new List<TextSpan>();
        var first = true;
        foreach (var child in cell)
        {
            if (child is ParagraphBlock paragraph)
            {
                if (!first)
                {
                    collected.Add(new TextSpan("\n", []));
                }
                collected.AddRange(ConvertInlines(paragraph.Inline, inTableCell: true).Items);
                first = false;
            }
        }

        return Spans.Create(collected);
    }

    private static bool TryExtractStandaloneImage(ContainerInline? container, out ImagePayload? payload)
    {
        payload = null;
        if (container is null)
        {
            return false;
        }

        LinkInline? imageInline = null;
        foreach (var inline in container)
        {
            if (inline is LiteralInline literal && string.IsNullOrWhiteSpace(literal.Content.ToString()))
            {
                continue;
            }

            if (inline is LinkInline { IsImage: true } img && imageInline is null)
            {
                imageInline = img;
                continue;
            }

            return false;
        }

        if (imageInline is null || !BlockPayloadSerializer.IsValidImageUrl(imageInline.Url, out var normalizedUrl))
        {
            return false;
        }

        var alt = ConvertInlines(imageInline).ToPlainText().Trim();
        var caption = string.IsNullOrWhiteSpace(imageInline.Title) ? null : imageInline.Title.Trim();
        if (alt.Length > BlockPayloadSerializer.MaxAltLength)
        {
            alt = alt[..BlockPayloadSerializer.MaxAltLength];
        }
        if (caption is not null && caption.Length > BlockPayloadSerializer.MaxCaptionLength)
        {
            caption = caption[..BlockPayloadSerializer.MaxCaptionLength];
        }

        payload = new ImagePayload(normalizedUrl, alt.Length == 0 ? null : alt, caption);
        return true;
    }

    private static (Spans Spans, bool IsTodo, bool Checked) ConvertListItemInlines(ContainerInline? container)
    {
        if (container is null)
        {
            return (Spans.Empty, false, false);
        }

        var first = container.FirstChild;
        if (first is TaskList taskList)
        {
            var collected = new List<TextSpan>();
            var activeMarks = new List<ActiveMark>();
            var trimLeadingSpace = true;

            for (var current = taskList.NextSibling; current is not null; current = current.NextSibling)
            {
                if (trimLeadingSpace && current is LiteralInline literal)
                {
                    var text = literal.Content.ToString().TrimStart(' ');
                    trimLeadingSpace = false;
                    if (text.Length > 0)
                    {
                        collected.Add(new TextSpan(text, SnapshotMarks(activeMarks)));
                    }
                    continue;
                }

                trimLeadingSpace = false;
                WalkInline(current, activeMarks, collected);
            }

            return (Spans.Create(collected), true, taskList.Checked);
        }

        return (ConvertInlines(container), false, false);
    }

    private readonly record struct ActiveMark(Mark Mark, bool FromHtml);

    private static Mark[] SnapshotMarks(List<ActiveMark> activeMarks)
    {
        if (activeMarks.Count == 0)
        {
            return [];
        }

        var snapshot = new Mark[activeMarks.Count];
        for (var i = 0; i < activeMarks.Count; i++)
        {
            snapshot[i] = activeMarks[i].Mark;
        }

        return snapshot;
    }

    private static Spans ParseInlineMarkdown(string markdown)
    {
        var doc = Markdig.Markdown.Parse(markdown, Pipeline);
        if (doc.FirstOrDefault() is ParagraphBlock paragraph)
        {
            return ConvertInlines(paragraph.Inline);
        }

        return Spans.FromPlainText(markdown);
    }

    private static Spans ConvertParagraphInlines(ParagraphBlock paragraph) =>
        ConvertInlines(paragraph.Inline, preserveSoftBreaks: paragraph.Parent is QuoteBlock and not AlertBlock);

    private static Spans ConvertInlines(ContainerInline? container, bool inTableCell = false, bool preserveSoftBreaks = false)
    {
        if (container is null)
        {
            return Spans.Empty;
        }

        var collected = new List<TextSpan>();
        var activeMarks = new List<ActiveMark>();
        foreach (var inline in container)
        {
            WalkInline(inline, activeMarks, collected, inTableCell, preserveSoftBreaks);
        }

        return Spans.Create(collected);
    }

    private static void WalkInline(
        Inline inline,
        List<ActiveMark> activeMarks,
        List<TextSpan> output,
        bool inTableCell = false,
        bool preserveSoftBreaks = false
    )
    {
        switch (inline)
        {
            case LiteralInline literal:
                output.Add(new TextSpan(literal.Content.ToString(), SnapshotMarks(activeMarks)));
                break;

            case HtmlEntityInline entity:
                output.Add(new TextSpan(entity.Transcoded.ToString(), SnapshotMarks(activeMarks)));
                break;

            case CodeInline code:
                var codeMarks = new List<Mark>(activeMarks.Count + 1);
                codeMarks.AddRange(SnapshotMarks(activeMarks));
                codeMarks.Add(Mark.Code);
                var codeContent = inTableCell ? code.Content.Replace("\\|", "|", StringComparison.Ordinal) : code.Content;
                output.Add(new TextSpan(codeContent, codeMarks));
                break;

            case MathInline math:
                var mathMarks = new List<Mark>(activeMarks.Count + 1);
                mathMarks.AddRange(SnapshotMarks(activeMarks));
                mathMarks.Add(Mark.Math);
                var mathContent = math.Content.ToString();
                if (inTableCell)
                {
                    mathContent = mathContent.Replace("\\|", "|", StringComparison.Ordinal);
                }
                output.Add(new TextSpan(mathContent, mathMarks));
                break;

            case LineBreakInline lineBreak:
                output.Add(new TextSpan(lineBreak.IsHard || preserveSoftBreaks ? "\n" : " ", SnapshotMarks(activeMarks)));
                break;

            case EmphasisInline emphasis:
                var mark = MapEmphasisMark(emphasis);
                if (mark is not null)
                {
                    activeMarks.Add(new ActiveMark(mark, FromHtml: false));
                }
                foreach (var child in emphasis)
                {
                    WalkInline(child, activeMarks, output, preserveSoftBreaks: preserveSoftBreaks);
                }
                if (mark is not null)
                {
                    RemoveLastMark(activeMarks, mark.Kind, fromHtml: false);
                }
                break;

            case LinkInline link:
                if (link.IsImage)
                {
                    var label = ConvertInlines(link).ToPlainText();
                    if (string.IsNullOrWhiteSpace(label))
                    {
                        label = link.Url ?? string.Empty;
                    }
                    if (Mark.IsValidLinkHref(link.Url, out var imgHref))
                    {
                        var imgMarks = new List<Mark>(activeMarks.Count + 1);
                        imgMarks.AddRange(SnapshotMarks(activeMarks));
                        imgMarks.Add(Mark.CreateLink(imgHref));
                        output.Add(new TextSpan(label, imgMarks));
                    }
                    else if (!string.IsNullOrEmpty(label))
                    {
                        output.Add(new TextSpan(label, SnapshotMarks(activeMarks)));
                    }
                }
                else if (Mark.IsValidLinkHref(link.Url, out var validHref))
                {
                    activeMarks.Add(new ActiveMark(Mark.CreateLink(validHref), FromHtml: false));
                    foreach (var child in link)
                    {
                        WalkInline(child, activeMarks, output, preserveSoftBreaks: preserveSoftBreaks);
                    }
                    RemoveLastMark(activeMarks, MarkKinds.Link, fromHtml: false);
                }
                else
                {
                    foreach (var child in link)
                    {
                        WalkInline(child, activeMarks, output, preserveSoftBreaks: preserveSoftBreaks);
                    }
                }
                break;

            case AutolinkInline autolink:
                var autoUrl = autolink.IsEmail ? $"mailto:{autolink.Url}" : autolink.Url;
                if (Mark.IsValidLinkHref(autoUrl, out var validAutoHref))
                {
                    var autoMarks = new List<Mark>(activeMarks.Count + 1);
                    autoMarks.AddRange(SnapshotMarks(activeMarks));
                    autoMarks.Add(Mark.CreateLink(validAutoHref));
                    output.Add(new TextSpan(autolink.Url, autoMarks));
                }
                else
                {
                    output.Add(new TextSpan(autolink.Url, SnapshotMarks(activeMarks)));
                }
                break;

            case FootnoteLink footnoteLink:
                if (footnoteLink.IsBackLink)
                {
                    break;
                }
                var rawFnId = footnoteLink.Footnote.Label?.TrimStart('^');
                var fnId = string.IsNullOrWhiteSpace(rawFnId) ? footnoteLink.Footnote.Order.ToString() : rawFnId;
                if (Mark.IsValidFootnoteId(fnId, out var normalizedFnId))
                {
                    var fnMarks = new List<Mark>(activeMarks.Count + 1);
                    fnMarks.AddRange(SnapshotMarks(activeMarks));
                    fnMarks.Add(Mark.CreateFootnoteRef(normalizedFnId));
                    output.Add(new TextSpan($"[^{normalizedFnId}]", fnMarks));
                }
                break;

            case HtmlInline htmlInline:
                HandleHtmlInline(htmlInline.Tag, activeMarks, output);
                break;

            case ContainerInline nested:
                foreach (var child in nested)
                {
                    WalkInline(child, activeMarks, output, preserveSoftBreaks: preserveSoftBreaks);
                }
                break;
        }
    }

    private static void HandleHtmlInline(string tag, List<ActiveMark> activeMarks, List<TextSpan> output)
    {
        var normalized = tag.Trim().ToLowerInvariant();
        if (normalized is "<br>" or "<br/>" or "<br />")
        {
            output.Add(new TextSpan("\n", SnapshotMarks(activeMarks)));
            return;
        }

        switch (normalized)
        {
            case "<strong>":
                activeMarks.Add(new ActiveMark(Mark.Bold, FromHtml: true));
                break;
            case "</strong>":
                RemoveLastMark(activeMarks, MarkKinds.Bold, fromHtml: true);
                break;
            case "<em>":
                activeMarks.Add(new ActiveMark(Mark.Italic, FromHtml: true));
                break;
            case "</em>":
                RemoveLastMark(activeMarks, MarkKinds.Italic, fromHtml: true);
                break;
            case "<del>":
                activeMarks.Add(new ActiveMark(Mark.Strike, FromHtml: true));
                break;
            case "</del>":
                RemoveLastMark(activeMarks, MarkKinds.Strike, fromHtml: true);
                break;
            case "<u>":
                activeMarks.Add(new ActiveMark(Mark.Underline, FromHtml: true));
                break;
            case "</u>":
                RemoveLastMark(activeMarks, MarkKinds.Underline, fromHtml: true);
                break;
            case "<kbd>":
                activeMarks.Add(new ActiveMark(Mark.Kbd, FromHtml: true));
                break;
            case "</kbd>":
                RemoveLastMark(activeMarks, MarkKinds.Kbd, fromHtml: true);
                break;
            case "<sup>":
                activeMarks.Add(new ActiveMark(Mark.Sup, FromHtml: true));
                break;
            case "</sup>":
                RemoveLastMark(activeMarks, MarkKinds.Sup, fromHtml: true);
                break;
            case "<sub>":
                activeMarks.Add(new ActiveMark(Mark.Sub, FromHtml: true));
                break;
            case "</sub>":
                RemoveLastMark(activeMarks, MarkKinds.Sub, fromHtml: true);
                break;
        }
    }

    private static void RemoveLastMark(List<ActiveMark> activeMarks, string kind, bool fromHtml)
    {
        for (var i = activeMarks.Count - 1; i >= 0; i--)
        {
            if (activeMarks[i].Mark.Kind == kind && activeMarks[i].FromHtml == fromHtml)
            {
                activeMarks.RemoveAt(i);
                return;
            }
        }
    }

    private static Mark? MapEmphasisMark(EmphasisInline emphasis) =>
        (emphasis.DelimiterChar, emphasis.DelimiterCount) switch
        {
            ('*' or '_', 1) => Mark.Italic,
            ('*' or '_', >= 2) => Mark.Bold,
            ('~', 1) => Mark.Sub,
            ('~', >= 2) => Mark.Strike,
            ('^', 1) => Mark.Sup,
            _ => null,
        };

    private static CalloutVariant MapAlertKind(string kind) =>
        kind.Trim().ToUpperInvariant() switch
        {
            "TIP" => CalloutVariant.Tip,
            "IMPORTANT" => CalloutVariant.Important,
            "WARNING" => CalloutVariant.Warning,
            "CAUTION" => CalloutVariant.Caution,
            _ => CalloutVariant.Note,
        };

    private static string? ExtractCodeCaption(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return null;
        }

        var match = CodeTitleRegex().Match(arguments);
        if (!match.Success)
        {
            return null;
        }

        var value = UnescapeCodeCaption(match.Groups["title"].Value).Trim();
        if (value.Length == 0)
        {
            return null;
        }

        return value.Length > BlockPayloadSerializer.MaxCaptionLength ? value[..BlockPayloadSerializer.MaxCaptionLength] : value;
    }

    private static string UnescapeCodeCaption(string escaped)
    {
        var sb = new StringBuilder(escaped.Length);
        for (var i = 0; i < escaped.Length; i++)
        {
            if (escaped[i] == '\\' && i + 1 < escaped.Length)
            {
                i++;
                switch (escaped[i])
                {
                    case 'n':
                        sb.Append('\n');
                        break;
                    case 'r':
                        sb.Append('\r');
                        break;
                    case '"':
                        sb.Append('"');
                        break;
                    case '\\':
                        sb.Append('\\');
                        break;
                    default:
                        sb.Append('\\').Append(escaped[i]);
                        break;
                }
            }
            else
            {
                sb.Append(escaped[i]);
            }
        }
        return sb.ToString();
    }

    private static string ExtractLines(LeafBlock leaf)
    {
        var lines = leaf.Lines;
        if (lines.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                builder.Append('\n');
            }
            builder.Append(lines.Lines[i].Slice.ToString());
        }

        return builder.ToString();
    }

    private static ParsedMarkdownBlock Make(string type, object payload)
    {
        var normalized = BlockPayloadSerializer.Serialize(type, payload);
        return new ParsedMarkdownBlock(type, normalized.ContentJson, normalized.PlainText, []);
    }

    [GeneratedRegex(@"^<details\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex DetailsOpenRegex();

    [GeneratedRegex(@"^</details>\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DetailsCloseRegex();

    [GeneratedRegex(@"^<details\b[^>]*>(?<inner>[\s\S]*?)</details>\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DetailsFullRegex();

    [GeneratedRegex(@"<summary\b[^>]*>(?<summary>[\s\S]*?)</summary>", RegexOptions.IgnoreCase)]
    private static partial Regex SummaryRegex();

    [GeneratedRegex(@"title=""(?<title>[\s\S]+)""(?:\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex CodeTitleRegex();
}
