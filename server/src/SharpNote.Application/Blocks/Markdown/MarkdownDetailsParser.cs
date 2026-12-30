using System.Text.RegularExpressions;
using Markdig.Syntax;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Blocks.Shared;
using SharpNote.Domain.Blocks;
using DomainBlock = SharpNote.Domain.Blocks.Block;
using MdBlock = Markdig.Syntax.Block;

namespace SharpNote.Application.Blocks.Markdown;

internal static partial class MarkdownDetailsParser
{
    public static Dictionary<int, int> BuildMatchMap(List<MdBlock> siblings)
    {
        var matches = new Dictionary<int, int>();
        var openStack = new Stack<int>();

        for (var i = 0; i < siblings.Count; i++)
        {
            if (siblings[i] is not HtmlBlock candidate)
            {
                continue;
            }

            var html = MarkdownImportContext.ExtractLines(candidate).Trim();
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

    public static bool TryConvert(
        List<MdBlock> siblings,
        Dictionary<int, int> detailsMatches,
        ref int index,
        int depth,
        MarkdownImportContext context,
        Func<IEnumerable<MdBlock>, int, MarkdownImportContext, List<ImportedBlock>> convertSequence,
        out List<ImportedBlock> output
    )
    {
        output = [];
        var firstHtml = MarkdownImportContext.ExtractLines((HtmlBlock)siblings[index]).Trim();
        if (!DetailsOpenRegex().IsMatch(firstHtml))
        {
            return false;
        }

        if (DetailsFullRegex().Match(firstHtml) is { Success: true } fullMatch)
        {
            var inner = fullMatch.Groups["inner"].Value;
            if (!DetailsOpenRegex().IsMatch(inner))
            {
                output.AddRange(BuildToggleFromInnerHtml(inner, [], depth, context, convertSequence));
                return true;
            }
        }

        if (!detailsMatches.TryGetValue(index, out var closingIndex))
        {
            return false;
        }

        var headerRemainder = DetailsOpenRegex().Replace(firstHtml, string.Empty, 1);
        var innerBlocks = siblings.Skip(index + 1).Take(closingIndex - index - 1).ToList();
        output.AddRange(BuildToggleFromInnerHtml(headerRemainder, innerBlocks, depth, context, convertSequence));
        index = closingIndex;
        return true;
    }

    private static List<ImportedBlock> BuildToggleFromInnerHtml(
        string headerHtml,
        List<MdBlock> innerBlocks,
        int depth,
        MarkdownImportContext context,
        Func<IEnumerable<MdBlock>, int, MarkdownImportContext, List<ImportedBlock>> convertSequence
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

        var summarySpans = string.IsNullOrEmpty(summaryText)
            ? Spans.Empty
            : MarkdownInlineConverter.ParseInlineMarkdown(summaryText, context.Pipeline);

        var children = new List<ImportedBlock>();
        var nextDepth = Math.Min(depth + 1, DomainBlock.MaxDepth);

        if (!string.IsNullOrWhiteSpace(extraMarkdown))
        {
            var extraDoc = Markdig.Markdown.Parse(extraMarkdown, context.Pipeline);
            children.AddRange(convertSequence(extraDoc, nextDepth, context));
        }

        if (innerBlocks.Count > 0 && !context.HasError)
        {
            children.AddRange(convertSequence(innerBlocks, nextDepth, context));
        }

        var toggle = MarkdownImportContext.Make(BlockTypes.Toggle, new TogglePayload(summarySpans));
        if (depth >= DomainBlock.MaxDepth)
        {
            var flat = new List<ImportedBlock> { toggle };
            flat.AddRange(children);
            return flat;
        }

        return [toggle with { Children = children }];
    }

    [GeneratedRegex(@"^<details\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex DetailsOpenRegex();

    [GeneratedRegex(@"^</details>\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DetailsCloseRegex();

    [GeneratedRegex(@"^<details\b[^>]*>(?<inner>[\s\S]*?)</details>\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DetailsFullRegex();

    [GeneratedRegex(@"<summary\b[^>]*>(?<summary>[\s\S]*?)</summary>", RegexOptions.IgnoreCase)]
    private static partial Regex SummaryRegex();
}
