using Markdig;
using Markdig.Extensions.Alerts;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Markdown;

internal readonly record struct InlineWalkOptions(bool InTableCell = false, bool PreserveSoftBreaks = false);

internal static class MarkdownInlineConverter
{
    private readonly record struct ActiveMark(Mark Mark, bool FromHtml);

    private static readonly Dictionary<string, (Mark Mark, bool IsOpening)> HtmlTagMarks = new(StringComparer.Ordinal)
    {
        ["<strong>"] = (Mark.Bold, true),
        ["</strong>"] = (Mark.Bold, false),
        ["<em>"] = (Mark.Italic, true),
        ["</em>"] = (Mark.Italic, false),
        ["<del>"] = (Mark.Strike, true),
        ["</del>"] = (Mark.Strike, false),
        ["<u>"] = (Mark.Underline, true),
        ["</u>"] = (Mark.Underline, false),
        ["<kbd>"] = (Mark.Kbd, true),
        ["</kbd>"] = (Mark.Kbd, false),
        ["<sup>"] = (Mark.Sup, true),
        ["</sup>"] = (Mark.Sup, false),
        ["<sub>"] = (Mark.Sub, true),
        ["</sub>"] = (Mark.Sub, false),
    };

    public static Spans ConvertParagraphInlines(ParagraphBlock paragraph) =>
        ConvertInlines(paragraph.Inline, new InlineWalkOptions(PreserveSoftBreaks: paragraph.Parent is QuoteBlock and not AlertBlock));

    public static Spans ConvertInlines(ContainerInline? container, InlineWalkOptions options = default)
    {
        if (container is null)
        {
            return Spans.Empty;
        }

        var collected = new List<TextSpan>();
        var activeMarks = new List<ActiveMark>();
        foreach (var inline in container)
        {
            WalkInline(inline, activeMarks, collected, options);
        }

        return Spans.Create(collected);
    }

    public static Spans ParseInlineMarkdown(string markdown, MarkdownPipeline pipeline)
    {
        var doc = Markdig.Markdown.Parse(markdown, pipeline);
        if (doc.FirstOrDefault() is ParagraphBlock paragraph)
        {
            return ConvertInlines(paragraph.Inline);
        }

        return Spans.FromPlainText(markdown);
    }

    public static (Spans Spans, bool IsTodo, bool Checked) ConvertListItemInlines(ContainerInline? container)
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
                WalkInline(current, activeMarks, collected, default);
            }

            return (Spans.Create(collected), true, taskList.Checked);
        }

        return (ConvertInlines(container), false, false);
    }

    public static bool TryExtractStandaloneImage(ContainerInline? container, out ImagePayload? payload)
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

        if (imageInline is null || !Mark.IsValidMediaUrl(imageInline.Url, out var normalizedUrl))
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

    private static void WalkInline(Inline inline, List<ActiveMark> activeMarks, List<TextSpan> output, InlineWalkOptions options)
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
                var codeContent = options.InTableCell ? code.Content.Replace("\\|", "|", StringComparison.Ordinal) : code.Content;
                output.Add(new TextSpan(codeContent, codeMarks));
                break;

            case MathInline math:
                var mathMarks = new List<Mark>(activeMarks.Count + 1);
                mathMarks.AddRange(SnapshotMarks(activeMarks));
                mathMarks.Add(Mark.Math);
                var mathContent = math.Content.ToString();
                if (options.InTableCell)
                {
                    mathContent = mathContent.Replace("\\|", "|", StringComparison.Ordinal);
                }

                output.Add(new TextSpan(mathContent, mathMarks));
                break;

            case LineBreakInline lineBreak:
                output.Add(new TextSpan(lineBreak.IsHard || options.PreserveSoftBreaks ? "\n" : " ", SnapshotMarks(activeMarks)));
                break;

            case EmphasisInline emphasis:
                var mark = MapEmphasisMark(emphasis);
                if (mark is not null)
                {
                    activeMarks.Add(new ActiveMark(mark, FromHtml: false));
                }

                foreach (var child in emphasis)
                {
                    WalkInline(child, activeMarks, output, options);
                }

                if (mark is not null)
                {
                    RemoveLastMark(activeMarks, mark.Kind, fromHtml: false);
                }

                break;

            case LinkInline link:
                WalkLinkInline(link, activeMarks, output, options);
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
                    WalkInline(child, activeMarks, output, options);
                }

                break;
        }
    }

    private static void WalkLinkInline(LinkInline link, List<ActiveMark> activeMarks, List<TextSpan> output, InlineWalkOptions options)
    {
        if (link.IsImage)
        {
            var label = ConvertInlines(link, options with { PreserveSoftBreaks = false }).ToPlainText();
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

            return;
        }

        if (Mark.IsValidLinkHref(link.Url, out var validHref))
        {
            activeMarks.Add(new ActiveMark(Mark.CreateLink(validHref), FromHtml: false));
            foreach (var child in link)
            {
                WalkInline(child, activeMarks, output, options);
            }

            RemoveLastMark(activeMarks, MarkKinds.Link, fromHtml: false);
            return;
        }

        foreach (var child in link)
        {
            WalkInline(child, activeMarks, output, options);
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

        if (!HtmlTagMarks.TryGetValue(normalized, out var entry))
        {
            return;
        }

        if (entry.IsOpening)
        {
            activeMarks.Add(new ActiveMark(entry.Mark, FromHtml: true));
        }
        else
        {
            RemoveLastMark(activeMarks, entry.Mark.Kind, fromHtml: true);
        }
    }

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
}
