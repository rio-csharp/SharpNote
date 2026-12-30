using System.Text;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Markdown;

internal enum InlineRenderContext
{
    Paragraph,
    SingleLine,
    TableCell,
}

internal static class MarkdownInlineRenderer
{
    public static string RenderSpans(Spans spans, InlineRenderContext context)
    {
        if (spans.Items.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var span in spans.Items)
        {
            builder.Append(RenderSpan(span, context));
        }

        return builder.ToString();
    }

    public static string RenderSpan(TextSpan span, InlineRenderContext context)
    {
        string? footnoteId = null;
        string? audioButtonHref = null;
        string? linkHref = null;
        var hasCode = false;
        var hasMath = false;
        var hasKbd = false;
        var hasSup = false;
        var hasSub = false;
        var hasUnderline = false;
        var hasStrike = false;
        var hasItalic = false;
        var hasBold = false;

        foreach (var mark in span.Marks)
        {
            switch (mark.Kind)
            {
                case MarkKinds.FootnoteRef when footnoteId is null && mark.FootnoteId is not null:
                    footnoteId = mark.FootnoteId;
                    break;
                case MarkKinds.AudioButton when audioButtonHref is null && mark.Href is not null:
                    audioButtonHref = mark.Href;
                    break;
                case MarkKinds.Link when linkHref is null && mark.Href is not null:
                    linkHref = mark.Href;
                    break;
                case MarkKinds.Code:
                    hasCode = true;
                    break;
                case MarkKinds.Math:
                    hasMath = true;
                    break;
                case MarkKinds.Kbd:
                    hasKbd = true;
                    break;
                case MarkKinds.Sup:
                    hasSup = true;
                    break;
                case MarkKinds.Sub:
                    hasSub = true;
                    break;
                case MarkKinds.Underline:
                    hasUnderline = true;
                    break;
                case MarkKinds.Strike:
                    hasStrike = true;
                    break;
                case MarkKinds.Italic:
                    hasItalic = true;
                    break;
                case MarkKinds.Bold:
                    hasBold = true;
                    break;
            }
        }

        if (footnoteId is not null)
        {
            return $"[^{footnoteId}]";
        }

        if (audioButtonHref is not null)
        {
            return $"[🔊]({FormatDestinationUrl(audioButtonHref)})";
        }

        var inTableCell = context == InlineRenderContext.TableCell;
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
            var escaped = EscapeInlineText(span.Text);
            text = context switch
            {
                InlineRenderContext.SingleLine or InlineRenderContext.TableCell => escaped.Replace("\n", "<br>", StringComparison.Ordinal),
                InlineRenderContext.Paragraph when HasAdjacentOrEdgeNewlines(escaped) => escaped.Replace(
                    "\n",
                    "<br>",
                    StringComparison.Ordinal
                ),
                _ => escaped.Replace("\n", "  \n", StringComparison.Ordinal),
            };
        }

        var hasEdgeWhitespace =
            !hasCode && !hasMath && span.Text.Length > 0 && (char.IsWhiteSpace(span.Text[0]) || char.IsWhiteSpace(span.Text[^1]));

        if (hasKbd)
        {
            text = $"<kbd>{text}</kbd>";
        }

        if (hasSup)
        {
            text = $"<sup>{text}</sup>";
        }

        if (hasSub)
        {
            text = $"<sub>{text}</sub>";
        }

        if (hasUnderline)
        {
            text = $"<u>{text}</u>";
        }

        if (hasStrike)
        {
            text = hasEdgeWhitespace ? $"<del>{text}</del>" : $"~~{text}~~";
        }

        if (hasItalic)
        {
            text = hasEdgeWhitespace ? $"<em>{text}</em>" : $"*{text}*";
        }

        if (hasBold)
        {
            text = hasEdgeWhitespace ? $"<strong>{text}</strong>" : $"**{text}**";
        }

        if (linkHref is not null)
        {
            text = $"[{text}]({FormatDestinationUrl(linkHref)})";
        }

        return text;
    }

    public static string FormatDestinationUrl(string url)
    {
        if (url.Any(ch => ch is '(' or ')' or '<' or '>' || char.IsWhiteSpace(ch)))
        {
            var safe = url.Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal);
            return $"<{safe}>";
        }

        return url;
    }

    public static int MaxConsecutiveChar(string text, char target)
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

    public static string EscapeInlineText(string text)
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

    public static string EscapeParagraphLineStarts(string rendered)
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

    private static bool HasAdjacentOrEdgeNewlines(string text) =>
        text.StartsWith('\n') || text.EndsWith('\n') || text.Contains("\n\n", StringComparison.Ordinal);
}
