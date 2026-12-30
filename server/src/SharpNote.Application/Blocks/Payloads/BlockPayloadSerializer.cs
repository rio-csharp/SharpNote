using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Payloads;

public static class BlockPayloadSerializer
{
    public const int MaxTableColumns = 50;
    public const int MaxTableRows = 500;
    public const int MaxLanguageLength = 64;
    public const int MaxCaptionLength = 500;
    public const int MaxAltLength = 500;

    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static bool TryNormalize(string type, JsonElement content, out NormalizedBlockPayload? normalized, out Error? error)
    {
        normalized = null;
        error = null;

        if (!BlockTypes.IsKnown(type))
        {
            error = BlockErrors.InvalidType(type);
            return false;
        }

        if (content.ValueKind != JsonValueKind.Object)
        {
            error = BlockErrors.InvalidPayload("Block content must be a JSON object.");
            return false;
        }

        if (content.GetRawText().Length > Block.MaxContentJsonLength * 2)
        {
            error = BlockErrors.InvalidPayload($"Block content cannot exceed {Block.MaxContentJsonLength} characters.");
            return false;
        }

        if (!TryParsePayload(type, content, out var payload, out error))
        {
            return false;
        }

        var result = Serialize(type, payload!);
        if (result.ContentJson.Length > Block.MaxContentJsonLength)
        {
            error = BlockErrors.InvalidPayload($"Block content cannot exceed {Block.MaxContentJsonLength} characters.");
            return false;
        }

        if (result.PlainText.Contains('\0'))
        {
            error = BlockErrors.InvalidPayload("Block text must not contain NUL characters.");
            return false;
        }

        normalized = result;
        return true;
    }

    public static NormalizedBlockPayload Serialize(string type, object payload)
    {
        if (payload is not BlockPayload typedPayload)
        {
            throw new ArgumentException($"Unsupported payload instance for block type '{type}'.", nameof(payload));
        }

        return Serialize(type, typedPayload);
    }

    public static NormalizedBlockPayload Serialize(string type, BlockPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            WritePayload(writer, type, payload);
            writer.WriteEndObject();
        }

        var json = Encoding.UTF8.GetString(stream.ToArray());
        return new NormalizedBlockPayload(json, ExtractPlainText(payload));
    }

    public static BlockPayload Deserialize(string type, string contentJson)
    {
        using var document = JsonDocument.Parse(contentJson);
        if (!TryParsePayload(type, document.RootElement, out var payload, out var error))
        {
            throw new InvalidOperationException($"Stored block content for '{type}' is invalid: {error?.Message}");
        }

        return payload!;
    }

    private static void WritePayload(Utf8JsonWriter writer, string type, BlockPayload payload)
    {
        switch (type, payload)
        {
            case (BlockTypes.Paragraph, ParagraphPayload paragraph):
                BlockMarkSerializer.WriteSpansProperty(writer, paragraph.Spans);
                break;
            case (BlockTypes.Heading, HeadingPayload heading):
                writer.WriteNumber("level", heading.Level);
                BlockMarkSerializer.WriteSpansProperty(writer, heading.Spans);
                break;
            case (BlockTypes.Quote, QuotePayload quote):
                BlockMarkSerializer.WriteSpansProperty(writer, quote.Spans);
                break;
            case (BlockTypes.Callout, CalloutPayload callout):
                writer.WriteString("variant", FormatCalloutVariant(callout.Variant));
                BlockMarkSerializer.WriteSpansProperty(writer, callout.Spans);
                break;
            case (BlockTypes.Toggle, TogglePayload toggle):
                BlockMarkSerializer.WriteSpansProperty(writer, toggle.Spans);
                break;
            case (BlockTypes.BulletedList, BulletedListPayload bullet):
                BlockMarkSerializer.WriteSpansProperty(writer, bullet.Spans);
                break;
            case (BlockTypes.NumberedList, NumberedListPayload numbered):
                if (numbered.Start is { } start)
                {
                    writer.WriteNumber("start", start);
                }

                BlockMarkSerializer.WriteSpansProperty(writer, numbered.Spans);
                break;
            case (BlockTypes.Todo, TodoPayload todo):
                writer.WriteBoolean("checked", todo.Checked);
                BlockMarkSerializer.WriteSpansProperty(writer, todo.Spans);
                break;
            case (BlockTypes.Code, CodePayload code):
                writer.WriteString("code", code.Code);
                writer.WriteString("language", code.Language);
                if (code.Caption is not null)
                {
                    writer.WriteString("caption", code.Caption);
                }

                break;
            case (BlockTypes.Divider, DividerPayload):
                break;
            case (BlockTypes.Table, TablePayload table):
                BlockTableSerializer.Write(writer, table);
                break;
            case (BlockTypes.Image, ImagePayload image):
                writer.WriteString("url", image.Url);
                if (image.Alt is not null)
                {
                    writer.WriteString("alt", image.Alt);
                }

                if (image.Caption is not null)
                {
                    writer.WriteString("caption", image.Caption);
                }

                break;
            case (BlockTypes.Audio, AudioPayload audio):
                writer.WriteString("url", audio.Url);
                if (audio.Title is not null)
                {
                    writer.WriteString("title", audio.Title);
                }

                if (audio.SubtitleUrl is not null)
                {
                    writer.WriteString("subtitleUrl", audio.SubtitleUrl);
                }

                if (audio.Caption is not null)
                {
                    writer.WriteString("caption", audio.Caption);
                }

                break;
            case (BlockTypes.Math, MathPayload math):
                writer.WriteString("expression", math.Expression);
                break;
            case (BlockTypes.Footnote, FootnotePayload footnote):
                writer.WriteString("identifier", footnote.Identifier);
                BlockMarkSerializer.WriteSpansProperty(writer, footnote.Spans);
                break;
            default:
                throw new ArgumentException($"Unknown block type '{type}' or mismatched payload '{payload.GetType().Name}'.", nameof(type));
        }
    }

    private static bool TryParsePayload(string type, JsonElement root, out BlockPayload? payload, out Error? error)
    {
        payload = null;
        error = null;

        switch (type)
        {
            case BlockTypes.Paragraph:
                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var paragraphSpans, out error))
                {
                    return false;
                }

                payload = new ParagraphPayload(paragraphSpans);
                return true;

            case BlockTypes.Heading:
                if (
                    !root.TryGetProperty("level", out var levelEl)
                    || levelEl.ValueKind != JsonValueKind.Number
                    || !levelEl.TryGetInt32(out var level)
                    || level < 1
                    || level > 6
                )
                {
                    error = BlockErrors.InvalidPayload("Heading level must be an integer between 1 and 6.");
                    return false;
                }

                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var headingSpans, out error))
                {
                    return false;
                }

                payload = new HeadingPayload(level, headingSpans);
                return true;

            case BlockTypes.Quote:
                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var quoteSpans, out error))
                {
                    return false;
                }

                payload = new QuotePayload(quoteSpans);
                return true;

            case BlockTypes.Callout:
                if (
                    !root.TryGetProperty("variant", out var variantEl)
                    || variantEl.ValueKind != JsonValueKind.String
                    || !TryParseCalloutVariant(variantEl.GetString(), out var variant)
                )
                {
                    error = BlockErrors.InvalidPayload("Callout variant must be one of: note, tip, important, warning, caution.");
                    return false;
                }

                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var calloutSpans, out error))
                {
                    return false;
                }

                payload = new CalloutPayload(variant, calloutSpans);
                return true;

            case BlockTypes.Toggle:
                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var toggleSpans, out error))
                {
                    return false;
                }

                payload = new TogglePayload(toggleSpans);
                return true;

            case BlockTypes.BulletedList:
                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var bulletSpans, out error))
                {
                    return false;
                }

                payload = new BulletedListPayload(bulletSpans);
                return true;

            case BlockTypes.NumberedList:
                int? start = null;
                if (root.TryGetProperty("start", out var startEl) && startEl.ValueKind != JsonValueKind.Null)
                {
                    if (startEl.ValueKind != JsonValueKind.Number || !startEl.TryGetInt32(out var startVal) || startVal < 1)
                    {
                        error = BlockErrors.InvalidPayload("Numbered list start must be an integer >= 1.");
                        return false;
                    }

                    start = startVal;
                }

                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var numberedSpans, out error))
                {
                    return false;
                }

                payload = new NumberedListPayload(numberedSpans, start);
                return true;

            case BlockTypes.Todo:
                if (
                    !root.TryGetProperty("checked", out var checkedEl)
                    || (checkedEl.ValueKind != JsonValueKind.True && checkedEl.ValueKind != JsonValueKind.False)
                )
                {
                    error = BlockErrors.InvalidPayload("Todo 'checked' must be a boolean.");
                    return false;
                }

                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var todoSpans, out error))
                {
                    return false;
                }

                payload = new TodoPayload(checkedEl.GetBoolean(), todoSpans);
                return true;

            case BlockTypes.Code:
                if (!root.TryGetProperty("code", out var codeEl) || codeEl.ValueKind != JsonValueKind.String)
                {
                    error = BlockErrors.InvalidPayload("Code block 'code' must be a string.");
                    return false;
                }

                var language = string.Empty;
                if (root.TryGetProperty("language", out var langEl) && langEl.ValueKind != JsonValueKind.Null)
                {
                    if (langEl.ValueKind != JsonValueKind.String)
                    {
                        error = BlockErrors.InvalidPayload("Code block 'language' must be a string.");
                        return false;
                    }

                    language = langEl.GetString()!.Trim();
                    if (language.Length > MaxLanguageLength)
                    {
                        error = BlockErrors.InvalidPayload($"Code block language cannot exceed {MaxLanguageLength} characters.");
                        return false;
                    }
                }

                if (!TryReadOptionalString(root, "caption", MaxCaptionLength, out var codeCaption, out error))
                {
                    return false;
                }

                var normalizedCode = codeEl.GetString()!.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                payload = new CodePayload(normalizedCode, language, codeCaption);
                return true;

            case BlockTypes.Divider:
                payload = new DividerPayload();
                return true;

            case BlockTypes.Table:
                if (!BlockTableSerializer.TryParse(root, out var tablePayload, out error))
                {
                    return false;
                }

                payload = tablePayload;
                return true;

            case BlockTypes.Image:
                if (
                    !root.TryGetProperty("url", out var urlEl)
                    || urlEl.ValueKind != JsonValueKind.String
                    || !Mark.IsValidMediaUrl(urlEl.GetString(), out var normalizedUrl)
                )
                {
                    error = BlockErrors.InvalidPayload("Image 'url' must be an http(s) URL or site-relative path.");
                    return false;
                }

                if (!TryReadOptionalString(root, "alt", MaxAltLength, out var alt, out error))
                {
                    return false;
                }

                if (!TryReadOptionalString(root, "caption", MaxCaptionLength, out var imageCaption, out error))
                {
                    return false;
                }

                payload = new ImagePayload(normalizedUrl, alt, imageCaption);
                return true;

            case BlockTypes.Audio:
                if (
                    !root.TryGetProperty("url", out var audioUrlEl)
                    || audioUrlEl.ValueKind != JsonValueKind.String
                    || !Mark.IsValidMediaUrl(audioUrlEl.GetString(), out var normalizedAudioUrl)
                )
                {
                    error = BlockErrors.InvalidPayload("Audio 'url' must be an http(s) URL or site-relative path.");
                    return false;
                }

                if (!TryReadOptionalString(root, "title", MaxAltLength, out var audioTitle, out error))
                {
                    return false;
                }

                string? normalizedSubtitleUrl = null;
                if (root.TryGetProperty("subtitleUrl", out var subUrlEl) && subUrlEl.ValueKind != JsonValueKind.Null)
                {
                    if (subUrlEl.ValueKind != JsonValueKind.String)
                    {
                        error = BlockErrors.InvalidPayload("Audio 'subtitleUrl' must be a string or null.");
                        return false;
                    }

                    var rawSubUrl = subUrlEl.GetString()!.Trim();
                    if (rawSubUrl.Length > 0)
                    {
                        if (!Mark.IsValidMediaUrl(rawSubUrl, out var parsedSubUrl))
                        {
                            error = BlockErrors.InvalidPayload("Audio 'subtitleUrl' must be an http(s) URL or site-relative path.");
                            return false;
                        }

                        normalizedSubtitleUrl = parsedSubUrl;
                    }
                }

                if (!TryReadOptionalString(root, "caption", MaxCaptionLength, out var audioCaption, out error))
                {
                    return false;
                }

                payload = new AudioPayload(normalizedAudioUrl, audioTitle, normalizedSubtitleUrl, audioCaption);
                return true;

            case BlockTypes.Math:
                if (!root.TryGetProperty("expression", out var exprEl) || exprEl.ValueKind != JsonValueKind.String)
                {
                    error = BlockErrors.InvalidPayload("Math block 'expression' must be a string.");
                    return false;
                }

                var normalizedExpr = exprEl.GetString()!.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                payload = new MathPayload(normalizedExpr);
                return true;

            case BlockTypes.Footnote:
                if (
                    !root.TryGetProperty("identifier", out var idEl)
                    || idEl.ValueKind != JsonValueKind.String
                    || !Mark.IsValidFootnoteId(idEl.GetString(), out var normalizedId)
                )
                {
                    error = BlockErrors.InvalidPayload("Footnote 'identifier' must be a non-empty token without whitespace.");
                    return false;
                }

                if (!BlockMarkSerializer.TryReadSpansProperty(root, out var footnoteSpans, out error))
                {
                    return false;
                }

                payload = new FootnotePayload(normalizedId, footnoteSpans);
                return true;

            default:
                error = BlockErrors.InvalidType(type);
                return false;
        }
    }

    private static bool TryReadOptionalString(JsonElement root, string propertyName, int maxLength, out string? value, out Error? error)
    {
        value = null;
        error = null;

        if (!root.TryGetProperty(propertyName, out var el) || el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.String)
        {
            error = BlockErrors.InvalidPayload($"Property '{propertyName}' must be a string or null.");
            return false;
        }

        var trimmed = el.GetString()!.Trim();
        if (trimmed.Length == 0)
        {
            return true;
        }

        if (trimmed.Contains('\0'))
        {
            error = BlockErrors.InvalidPayload($"Property '{propertyName}' contains invalid NUL characters.");
            return false;
        }

        if (trimmed.Length > maxLength)
        {
            error = BlockErrors.InvalidPayload($"Property '{propertyName}' cannot exceed {maxLength} characters.");
            return false;
        }

        value = trimmed;
        return true;
    }

    private static string ExtractPlainText(BlockPayload payload) =>
        payload switch
        {
            ParagraphPayload p => p.Spans.ToPlainText(),
            HeadingPayload h => h.Spans.ToPlainText(),
            QuotePayload q => q.Spans.ToPlainText(),
            CalloutPayload c => c.Spans.ToPlainText(),
            TogglePayload t => t.Spans.ToPlainText(),
            BulletedListPayload b => b.Spans.ToPlainText(),
            NumberedListPayload n => n.Spans.ToPlainText(),
            TodoPayload todo => todo.Spans.ToPlainText(),
            CodePayload code => code.Code,
            DividerPayload => string.Empty,
            TablePayload table => BlockTableSerializer.ExtractPlainText(table),
            ImagePayload image => image.Caption ?? image.Alt ?? string.Empty,
            AudioPayload audio => audio.Title ?? audio.Caption ?? string.Empty,
            MathPayload math => math.Expression,
            FootnotePayload footnote => footnote.Spans.ToPlainText(),
            _ => string.Empty,
        };

    private static bool TryParseCalloutVariant(string? value, out CalloutVariant variant)
    {
        var parsed = value switch
        {
            "note" => CalloutVariant.Note,
            "tip" => CalloutVariant.Tip,
            "important" => CalloutVariant.Important,
            "warning" => CalloutVariant.Warning,
            "caution" => CalloutVariant.Caution,
            _ => (CalloutVariant?)null,
        };

        variant = parsed ?? default;
        return parsed.HasValue;
    }

    private static string FormatCalloutVariant(CalloutVariant variant) =>
        variant switch
        {
            CalloutVariant.Note => "note",
            CalloutVariant.Tip => "tip",
            CalloutVariant.Important => "important",
            CalloutVariant.Warning => "warning",
            CalloutVariant.Caution => "caution",
            _ => throw new ArgumentOutOfRangeException(nameof(variant)),
        };
}
