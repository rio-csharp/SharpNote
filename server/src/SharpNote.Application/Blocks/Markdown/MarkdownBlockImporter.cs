using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.Alerts;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Blocks.Shared;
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

    public static Result<IReadOnlyList<ImportedBlock>> Parse(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return Result.Success<IReadOnlyList<ImportedBlock>>([]);
        }

        var normalized = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var document = Markdig.Markdown.Parse(normalized, Pipeline);
        var context = new MarkdownImportContext(Pipeline);
        var parsed = ConvertBlockSequence(document, depth: 1, context);
        if (context.ValidationError is not null)
        {
            return context.ValidationError;
        }

        if (FindContentSizeError(parsed) is { } sizeError)
        {
            return sizeError;
        }

        return Result.Success<IReadOnlyList<ImportedBlock>>(parsed);
    }

    private static Error? FindContentSizeError(IReadOnlyList<ImportedBlock> blocks)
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

    private static List<ImportedBlock> ConvertBlockSequence(IEnumerable<MdBlock> blocks, int depth, MarkdownImportContext context)
    {
        var list = blocks.ToList();
        var detailsMatches = MarkdownDetailsParser.BuildMatchMap(list);
        var result = new List<ImportedBlock>();

        for (var i = 0; i < list.Count && !context.HasError; i++)
        {
            var block = list[i];

            if (
                block is HtmlBlock
                && MarkdownDetailsParser.TryConvert(list, detailsMatches, ref i, depth, context, ConvertBlockSequence, out var toggleBlocks)
            )
            {
                result.AddRange(toggleBlocks);
                continue;
            }

            ConvertBlock(block, depth, result, context);
        }

        return result;
    }

    private static void ConvertBlock(MdBlock block, int depth, List<ImportedBlock> output, MarkdownImportContext context)
    {
        switch (block)
        {
            case HeadingBlock heading:
                var level = Math.Clamp(heading.Level, 1, 6);
                var headingSpans = MarkdownInlineConverter.ConvertInlines(heading.Inline);
                output.Add(MarkdownImportContext.Make(BlockTypes.Heading, new HeadingPayload(level, headingSpans)));
                break;

            case ParagraphBlock paragraph:
                if (MarkdownInlineConverter.TryExtractStandaloneImage(paragraph.Inline, out var imagePayload))
                {
                    output.Add(MarkdownImportContext.Make(BlockTypes.Image, imagePayload!));
                }
                else
                {
                    output.Add(
                        MarkdownImportContext.Make(
                            BlockTypes.Paragraph,
                            new ParagraphPayload(MarkdownInlineConverter.ConvertParagraphInlines(paragraph))
                        )
                    );
                }

                break;

            case AlertBlock alert:
                ConvertContainerWithFirstParagraph(
                    alert,
                    depth,
                    firstSpans =>
                        MarkdownImportContext.Make(BlockTypes.Callout, new CalloutPayload(MapAlertKind(alert.Kind.ToString()), firstSpans)),
                    output,
                    context
                );
                break;

            case QuoteBlock quote:
                ConvertContainerWithFirstParagraph(
                    quote,
                    depth,
                    firstSpans => MarkdownImportContext.Make(BlockTypes.Quote, new QuotePayload(firstSpans)),
                    output,
                    context
                );
                break;

            case ListBlock listBlock:
                ConvertList(listBlock, depth, output, context);
                break;

            case MathBlock mathBlock:
                output.Add(MarkdownImportContext.Make(BlockTypes.Math, new MathPayload(MarkdownImportContext.ExtractLines(mathBlock))));
                break;

            case FencedCodeBlock fencedCode:
                ConvertFencedCodeBlock(fencedCode, output);
                break;

            case CodeBlock indentedCode:
                output.Add(
                    MarkdownImportContext.Make(
                        BlockTypes.Code,
                        new CodePayload(MarkdownImportContext.ExtractLines(indentedCode), string.Empty)
                    )
                );
                break;

            case ThematicBreakBlock:
                output.Add(MarkdownImportContext.Make(BlockTypes.Divider, new DividerPayload()));
                break;

            case Table table:
                if (MarkdownTableConverter.TryConvert(table, context, out var tableBlock))
                {
                    output.Add(tableBlock!);
                }

                break;

            case FootnoteGroup footnoteGroup:
                foreach (var child in footnoteGroup)
                {
                    if (context.HasError)
                    {
                        break;
                    }

                    if (child is Footnote footnote)
                    {
                        ConvertFootnote(footnote, depth, output, context);
                    }
                }

                break;

            case HtmlBlock html:
                var rawHtml = MarkdownImportContext.ExtractLines(html).TrimEnd('\n');
                if (!string.IsNullOrWhiteSpace(rawHtml))
                {
                    output.Add(MarkdownImportContext.Make(BlockTypes.Code, new CodePayload(rawHtml, "html")));
                }

                break;

            case LinkReferenceDefinitionGroup:
                break;

            case ContainerBlock container:
                output.AddRange(ConvertBlockSequence(container, depth, context));
                break;
        }
    }

    private static void ConvertFencedCodeBlock(FencedCodeBlock fencedCode, List<ImportedBlock> output)
    {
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

        var codeLines = MarkdownImportContext.ExtractLines(fencedCode);
        if (caption is null && string.Equals(language, "math", StringComparison.OrdinalIgnoreCase))
        {
            output.Add(MarkdownImportContext.Make(BlockTypes.Math, new MathPayload(codeLines)));
        }
        else
        {
            output.Add(MarkdownImportContext.Make(BlockTypes.Code, new CodePayload(codeLines, language, caption)));
        }
    }

    private static void ConvertContainerWithFirstParagraph(
        ContainerBlock container,
        int depth,
        Func<Spans, ImportedBlock> createParent,
        List<ImportedBlock> output,
        MarkdownImportContext context
    )
    {
        var rawChildren = container.ToList();
        var firstSpans = Spans.Empty;
        var startIndex = 0;

        if (rawChildren.Count > 0 && rawChildren[0] is ParagraphBlock firstParagraph)
        {
            firstSpans = MarkdownInlineConverter.ConvertParagraphInlines(firstParagraph);
            startIndex = 1;
        }

        var remaining = rawChildren.Skip(startIndex);
        if (depth >= DomainBlock.MaxDepth)
        {
            output.Add(createParent(firstSpans));
            output.AddRange(ConvertBlockSequence(remaining, depth, context));
            return;
        }

        var children = ConvertBlockSequence(remaining, depth + 1, context);
        var parent = createParent(firstSpans);
        output.Add(parent with { Children = children });
    }

    private static void ConvertList(ListBlock listBlock, int depth, List<ImportedBlock> output, MarkdownImportContext context)
    {
        int? orderedStart = null;
        if (listBlock.IsOrdered && int.TryParse(listBlock.OrderedStart, out var parsedStart) && parsedStart > 1)
        {
            orderedStart = parsedStart;
        }

        var isFirst = true;
        foreach (var child in listBlock)
        {
            if (context.HasError)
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
                (itemSpans, isTodo, todoChecked) = MarkdownInlineConverter.ConvertListItemInlines(firstParagraph.Inline);
                startIndex = 1;
            }

            ImportedBlock created;
            if (isTodo)
            {
                created = MarkdownImportContext.Make(BlockTypes.Todo, new TodoPayload(todoChecked, itemSpans));
            }
            else if (listBlock.IsOrdered)
            {
                created = MarkdownImportContext.Make(
                    BlockTypes.NumberedList,
                    new NumberedListPayload(itemSpans, isFirst ? orderedStart : null)
                );
            }
            else
            {
                created = MarkdownImportContext.Make(BlockTypes.BulletedList, new BulletedListPayload(itemSpans));
            }

            isFirst = false;

            var remaining = itemBlocks.Skip(startIndex);
            if (depth >= DomainBlock.MaxDepth)
            {
                output.Add(created);
                output.AddRange(ConvertBlockSequence(remaining, depth, context));
            }
            else
            {
                var nested = ConvertBlockSequence(remaining, depth + 1, context);
                output.Add(created with { Children = nested });
            }
        }
    }

    private static void ConvertFootnote(Footnote footnote, int depth, List<ImportedBlock> output, MarkdownImportContext context)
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
            firstSpans => MarkdownImportContext.Make(BlockTypes.Footnote, new FootnotePayload(normalizedId, firstSpans)),
            output,
            context
        );
    }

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

    [GeneratedRegex(@"title=""(?<title>[\s\S]+)""(?:\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex CodeTitleRegex();
}
