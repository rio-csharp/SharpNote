using System.Text.Json;
using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Payloads;

internal static class BlockMarkSerializer
{
    public static bool TryReadSpansProperty(JsonElement root, out Spans spans, out Error? error)
    {
        spans = Spans.Empty;
        error = null;

        if (!root.TryGetProperty("spans", out var spansEl))
        {
            error = BlockErrors.InvalidPayload("Block content must include a 'spans' array.");
            return false;
        }

        return TryReadSpansArray(spansEl, out spans, out error);
    }

    public static bool TryReadSpansArray(JsonElement spansEl, out Spans spans, out Error? error)
    {
        spans = Spans.Empty;
        error = null;

        if (spansEl.ValueKind != JsonValueKind.Array)
        {
            error = BlockErrors.InvalidPayload("'spans' must be an array.");
            return false;
        }

        var list = new List<TextSpan>();
        foreach (var item in spansEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                error = BlockErrors.InvalidPayload("Each span must be an object.");
                return false;
            }

            if (!item.TryGetProperty("text", out var textEl) || textEl.ValueKind != JsonValueKind.String)
            {
                error = BlockErrors.InvalidPayload("Each span must have a string 'text' property.");
                return false;
            }

            var marks = new List<Mark>();
            if (item.TryGetProperty("marks", out var marksEl) && marksEl.ValueKind != JsonValueKind.Null)
            {
                if (marksEl.ValueKind != JsonValueKind.Array)
                {
                    error = BlockErrors.InvalidPayload("Span 'marks' must be an array.");
                    return false;
                }

                foreach (var markEl in marksEl.EnumerateArray())
                {
                    if (!TryParseMark(markEl, out var mark, out error))
                    {
                        return false;
                    }

                    marks.Add(mark!);
                }
            }

            list.Add(new TextSpan(textEl.GetString()!, marks));
        }

        spans = Spans.Create(list);
        return true;
    }

    public static void WriteSpansProperty(Utf8JsonWriter writer, Spans spans)
    {
        writer.WritePropertyName("spans");
        WriteSpansArray(writer, spans);
    }

    public static void WriteSpansArray(Utf8JsonWriter writer, Spans spans)
    {
        writer.WriteStartArray();
        foreach (var item in spans.Items)
        {
            writer.WriteStartObject();
            writer.WriteString("text", item.Text);
            if (item.Marks.Count > 0)
            {
                writer.WritePropertyName("marks");
                writer.WriteStartArray();
                foreach (var mark in item.Marks)
                {
                    writer.WriteStartObject();
                    writer.WriteString("kind", mark.Kind);
                    if (mark.Href is not null)
                    {
                        writer.WriteString("href", mark.Href);
                    }

                    if (mark.Color is { } color)
                    {
                        writer.WriteString("name", FormatPaletteColor(color));
                    }

                    if (mark.FootnoteId is not null)
                    {
                        writer.WriteString("id", mark.FootnoteId);
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static bool TryParseMark(JsonElement markEl, out Mark? mark, out Error? error)
    {
        mark = null;
        error = null;

        if (
            markEl.ValueKind != JsonValueKind.Object
            || !markEl.TryGetProperty("kind", out var kindEl)
            || kindEl.ValueKind != JsonValueKind.String
        )
        {
            error = BlockErrors.InvalidPayload("Each mark must be an object with a string 'kind'.");
            return false;
        }

        var kind = kindEl.GetString()!;
        switch (kind)
        {
            case MarkKinds.Bold:
                mark = Mark.Bold;
                return true;
            case MarkKinds.Italic:
                mark = Mark.Italic;
                return true;
            case MarkKinds.Underline:
                mark = Mark.Underline;
                return true;
            case MarkKinds.Strike:
                mark = Mark.Strike;
                return true;
            case MarkKinds.Code:
                mark = Mark.Code;
                return true;
            case MarkKinds.Kbd:
                mark = Mark.Kbd;
                return true;
            case MarkKinds.Sup:
                mark = Mark.Sup;
                return true;
            case MarkKinds.Sub:
                mark = Mark.Sub;
                return true;
            case MarkKinds.Math:
                mark = Mark.Math;
                return true;
            case MarkKinds.Pronunciation:
                mark = Mark.Pronunciation;
                return true;
            case MarkKinds.Link:
                if (
                    !markEl.TryGetProperty("href", out var hrefEl)
                    || hrefEl.ValueKind != JsonValueKind.String
                    || !Mark.IsValidLinkHref(hrefEl.GetString(), out var normalizedHref)
                )
                {
                    error = BlockErrors.InvalidPayload("Link mark 'href' must be an http(s), mailto, or #anchor URL.");
                    return false;
                }

                mark = Mark.CreateLink(normalizedHref);
                return true;
            case MarkKinds.Color:
                if (
                    !markEl.TryGetProperty("name", out var colorEl)
                    || colorEl.ValueKind != JsonValueKind.String
                    || !TryParsePaletteColor(colorEl.GetString(), out var color)
                )
                {
                    error = BlockErrors.InvalidPayload("Color mark 'name' is invalid.");
                    return false;
                }

                mark = Mark.CreateColor(color);
                return true;
            case MarkKinds.Highlight:
                if (
                    !markEl.TryGetProperty("name", out var highlightEl)
                    || highlightEl.ValueKind != JsonValueKind.String
                    || !TryParsePaletteColor(highlightEl.GetString(), out var highlight)
                )
                {
                    error = BlockErrors.InvalidPayload("Highlight mark 'name' is invalid.");
                    return false;
                }

                mark = Mark.CreateHighlight(highlight);
                return true;
            case MarkKinds.FootnoteRef:
                if (
                    !markEl.TryGetProperty("id", out var fnIdEl)
                    || fnIdEl.ValueKind != JsonValueKind.String
                    || !Mark.IsValidFootnoteId(fnIdEl.GetString(), out var normalizedFnId)
                )
                {
                    error = BlockErrors.InvalidPayload("FootnoteRef mark 'id' is invalid.");
                    return false;
                }

                mark = Mark.CreateFootnoteRef(normalizedFnId);
                return true;
            case MarkKinds.Audio:
                if (
                    !markEl.TryGetProperty("href", out var audioHrefEl)
                    || audioHrefEl.ValueKind != JsonValueKind.String
                    || !Mark.IsValidMediaUrl(audioHrefEl.GetString(), out var normalizedAudioHref)
                )
                {
                    error = BlockErrors.InvalidPayload("Audio mark 'href' must be an http(s) URL or site-relative path.");
                    return false;
                }

                mark = Mark.CreateAudio(normalizedAudioHref);
                return true;
            case MarkKinds.AudioButton:
                if (
                    !markEl.TryGetProperty("href", out var audioBtnHrefEl)
                    || audioBtnHrefEl.ValueKind != JsonValueKind.String
                    || !Mark.IsValidMediaUrl(audioBtnHrefEl.GetString(), out var normalizedAudioBtnHref)
                )
                {
                    error = BlockErrors.InvalidPayload("AudioButton mark 'href' must be an http(s) URL or site-relative path.");
                    return false;
                }

                mark = Mark.CreateAudioButton(normalizedAudioBtnHref);
                return true;
            default:
                error = BlockErrors.InvalidPayload($"Unknown mark kind '{kind}'.");
                return false;
        }
    }

    private static bool TryParsePaletteColor(string? value, out PaletteColor color)
    {
        var parsed = value switch
        {
            "primary" => PaletteColor.Primary,
            "info" => PaletteColor.Info,
            "success" => PaletteColor.Success,
            "warning" => PaletteColor.Warning,
            "danger" => PaletteColor.Danger,
            "muted" => PaletteColor.Muted,
            _ => (PaletteColor?)null,
        };

        color = parsed ?? default;
        return parsed.HasValue;
    }

    private static string FormatPaletteColor(PaletteColor color) =>
        color switch
        {
            PaletteColor.Primary => "primary",
            PaletteColor.Info => "info",
            PaletteColor.Success => "success",
            PaletteColor.Warning => "warning",
            PaletteColor.Danger => "danger",
            PaletteColor.Muted => "muted",
            _ => throw new ArgumentOutOfRangeException(nameof(color)),
        };
}
