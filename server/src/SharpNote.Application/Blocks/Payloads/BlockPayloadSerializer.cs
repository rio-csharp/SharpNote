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
    public const int MaxImageUrlLength = 2048;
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
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            switch (type)
            {
                case BlockTypes.Paragraph:
                    WriteSpansProperty(writer, ((ParagraphPayload)payload).Spans);
                    break;
                case BlockTypes.Heading:
                    var heading = (HeadingPayload)payload;
                    writer.WriteNumber("level", heading.Level);
                    WriteSpansProperty(writer, heading.Spans);
                    break;
                case BlockTypes.Quote:
                    WriteSpansProperty(writer, ((QuotePayload)payload).Spans);
                    break;
                case BlockTypes.Callout:
                    var callout = (CalloutPayload)payload;
                    writer.WriteString("variant", FormatCalloutVariant(callout.Variant));
                    WriteSpansProperty(writer, callout.Spans);
                    break;
                case BlockTypes.Toggle:
                    WriteSpansProperty(writer, ((TogglePayload)payload).Spans);
                    break;
                case BlockTypes.BulletedList:
                    WriteSpansProperty(writer, ((BulletedListPayload)payload).Spans);
                    break;
                case BlockTypes.NumberedList:
                    var numbered = (NumberedListPayload)payload;
                    if (numbered.Start is { } start)
                    {
                        writer.WriteNumber("start", start);
                    }
                    WriteSpansProperty(writer, numbered.Spans);
                    break;
                case BlockTypes.Todo:
                    var todo = (TodoPayload)payload;
                    writer.WriteBoolean("checked", todo.Checked);
                    WriteSpansProperty(writer, todo.Spans);
                    break;
                case BlockTypes.Code:
                    var code = (CodePayload)payload;
                    writer.WriteString("code", code.Code);
                    writer.WriteString("language", code.Language);
                    if (code.Caption is not null)
                    {
                        writer.WriteString("caption", code.Caption);
                    }
                    break;
                case BlockTypes.Divider:
                    break;
                case BlockTypes.Table:
                    var table = (TablePayload)payload;
                    writer.WritePropertyName("alignments");
                    writer.WriteStartArray();
                    foreach (var alignment in table.Alignments)
                    {
                        writer.WriteStringValue(FormatAlignment(alignment));
                    }
                    writer.WriteEndArray();
                    if (table.Header is not null)
                    {
                        writer.WritePropertyName("header");
                        writer.WriteStartArray();
                        foreach (var cell in table.Header)
                        {
                            WriteSpansArray(writer, cell);
                        }
                        writer.WriteEndArray();
                    }
                    writer.WritePropertyName("rows");
                    writer.WriteStartArray();
                    foreach (var row in table.Rows)
                    {
                        writer.WriteStartArray();
                        foreach (var cell in row)
                        {
                            WriteSpansArray(writer, cell);
                        }
                        writer.WriteEndArray();
                    }
                    writer.WriteEndArray();
                    break;
                case BlockTypes.Image:
                    var image = (ImagePayload)payload;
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
                case BlockTypes.Audio:
                    var audio = (AudioPayload)payload;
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
                case BlockTypes.Math:
                    writer.WriteString("expression", ((MathPayload)payload).Expression);
                    break;
                case BlockTypes.Footnote:
                    var footnote = (FootnotePayload)payload;
                    writer.WriteString("identifier", footnote.Identifier);
                    WriteSpansProperty(writer, footnote.Spans);
                    break;
                default:
                    throw new ArgumentException($"Unknown block type '{type}'.", nameof(type));
            }
            writer.WriteEndObject();
        }

        var json = Encoding.UTF8.GetString(stream.ToArray());
        return new NormalizedBlockPayload(json, ExtractPlainText(type, payload));
    }

    public static object Deserialize(string type, string contentJson)
    {
        using var document = JsonDocument.Parse(contentJson);
        if (!TryParsePayload(type, document.RootElement, out var payload, out var error))
        {
            throw new InvalidOperationException($"Stored block content for '{type}' is invalid: {error?.Message}");
        }

        return payload!;
    }

    public static bool IsValidImageUrl(string? url, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        var trimmed = url.Trim();
        if (trimmed.Length > MaxImageUrlLength || trimmed.Any(char.IsControl))
        {
            return false;
        }

        if (trimmed.StartsWith('/') && !trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            normalized = trimmed;
            return true;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (
            !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        normalized = trimmed;
        return true;
    }

    private static bool TryParsePayload(string type, JsonElement root, out object? payload, out Error? error)
    {
        payload = null;
        error = null;

        switch (type)
        {
            case BlockTypes.Paragraph:
                if (!TryReadSpansProperty(root, out var paragraphSpans, out error))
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
                if (!TryReadSpansProperty(root, out var headingSpans, out error))
                {
                    return false;
                }
                payload = new HeadingPayload(level, headingSpans);
                return true;

            case BlockTypes.Quote:
                if (!TryReadSpansProperty(root, out var quoteSpans, out error))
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
                if (!TryReadSpansProperty(root, out var calloutSpans, out error))
                {
                    return false;
                }
                payload = new CalloutPayload(variant, calloutSpans);
                return true;

            case BlockTypes.Toggle:
                if (!TryReadSpansProperty(root, out var toggleSpans, out error))
                {
                    return false;
                }
                payload = new TogglePayload(toggleSpans);
                return true;

            case BlockTypes.BulletedList:
                if (!TryReadSpansProperty(root, out var bulletSpans, out error))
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
                if (!TryReadSpansProperty(root, out var numberedSpans, out error))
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
                if (!TryReadSpansProperty(root, out var todoSpans, out error))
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
                return TryParseTable(root, out payload, out error);

            case BlockTypes.Image:
                if (
                    !root.TryGetProperty("url", out var urlEl)
                    || urlEl.ValueKind != JsonValueKind.String
                    || !IsValidImageUrl(urlEl.GetString(), out var normalizedUrl)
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
                if (!TryReadSpansProperty(root, out var footnoteSpans, out error))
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

    private static bool TryParseTable(JsonElement root, out object? payload, out Error? error)
    {
        payload = null;
        error = null;

        if (!root.TryGetProperty("alignments", out var alignmentsEl) || alignmentsEl.ValueKind != JsonValueKind.Array)
        {
            error = BlockErrors.InvalidPayload("Table 'alignments' must be an array.");
            return false;
        }

        var alignments = new List<TableColumnAlignment>();
        foreach (var item in alignmentsEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || !TryParseAlignment(item.GetString(), out var alignment))
            {
                error = BlockErrors.InvalidPayload("Table alignment must be one of: none, left, center, right.");
                return false;
            }
            alignments.Add(alignment);
        }

        if (alignments.Count == 0 || alignments.Count > MaxTableColumns)
        {
            error = BlockErrors.InvalidPayload($"Table must have between 1 and {MaxTableColumns} columns.");
            return false;
        }

        IReadOnlyList<Spans>? header = null;
        if (root.TryGetProperty("header", out var headerEl) && headerEl.ValueKind != JsonValueKind.Null)
        {
            if (headerEl.ValueKind != JsonValueKind.Array)
            {
                error = BlockErrors.InvalidPayload("Table 'header' must be an array of cells or null.");
                return false;
            }

            if (!TryReadTableRow(headerEl, alignments.Count, out var parsedHeader, out error))
            {
                return false;
            }

            header = parsedHeader;
        }

        if (!root.TryGetProperty("rows", out var rowsEl) || rowsEl.ValueKind != JsonValueKind.Array)
        {
            error = BlockErrors.InvalidPayload("Table 'rows' must be an array.");
            return false;
        }

        var rows = new List<IReadOnlyList<Spans>>();
        foreach (var rowEl in rowsEl.EnumerateArray())
        {
            if (rows.Count >= MaxTableRows)
            {
                error = BlockErrors.InvalidPayload($"Table cannot have more than {MaxTableRows} rows.");
                return false;
            }

            if (rowEl.ValueKind != JsonValueKind.Array || !TryReadTableRow(rowEl, alignments.Count, out var parsedRow, out error))
            {
                error ??= BlockErrors.InvalidPayload("Each table row must be an array of cells.");
                return false;
            }

            rows.Add(parsedRow!);
        }

        payload = new TablePayload(alignments, header, rows);
        return true;
    }

    private static bool TryReadTableRow(JsonElement rowEl, int expectedColumns, out IReadOnlyList<Spans>? cells, out Error? error)
    {
        cells = null;
        error = null;

        var list = new List<Spans>(expectedColumns);
        foreach (var cellEl in rowEl.EnumerateArray())
        {
            if (!TryReadSpansArray(cellEl, out var cellSpans, out error))
            {
                return false;
            }
            list.Add(cellSpans);
        }

        if (list.Count != expectedColumns)
        {
            error = BlockErrors.InvalidPayload($"Each table row must contain exactly {expectedColumns} cells.");
            return false;
        }

        cells = list;
        return true;
    }

    private static bool TryReadSpansProperty(JsonElement root, out Spans spans, out Error? error)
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

    private static bool TryReadSpansArray(JsonElement spansEl, out Spans spans, out Error? error)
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
            case MarkKinds.Pronunciation:
                mark = Mark.Pronunciation;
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

    private static void WriteSpansProperty(Utf8JsonWriter writer, Spans spans)
    {
        writer.WritePropertyName("spans");
        WriteSpansArray(writer, spans);
    }

    private static void WriteSpansArray(Utf8JsonWriter writer, Spans spans)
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

    private static string ExtractPlainText(string type, object payload) =>
        type switch
        {
            BlockTypes.Paragraph => ((ParagraphPayload)payload).Spans.ToPlainText(),
            BlockTypes.Heading => ((HeadingPayload)payload).Spans.ToPlainText(),
            BlockTypes.Quote => ((QuotePayload)payload).Spans.ToPlainText(),
            BlockTypes.Callout => ((CalloutPayload)payload).Spans.ToPlainText(),
            BlockTypes.Toggle => ((TogglePayload)payload).Spans.ToPlainText(),
            BlockTypes.BulletedList => ((BulletedListPayload)payload).Spans.ToPlainText(),
            BlockTypes.NumberedList => ((NumberedListPayload)payload).Spans.ToPlainText(),
            BlockTypes.Todo => ((TodoPayload)payload).Spans.ToPlainText(),
            BlockTypes.Code => ((CodePayload)payload).Code,
            BlockTypes.Divider => string.Empty,
            BlockTypes.Table => ExtractTablePlainText((TablePayload)payload),
            BlockTypes.Image => ((ImagePayload)payload).Caption ?? ((ImagePayload)payload).Alt ?? string.Empty,
            BlockTypes.Audio => ((AudioPayload)payload).Title ?? ((AudioPayload)payload).Caption ?? string.Empty,
            BlockTypes.Math => ((MathPayload)payload).Expression,
            BlockTypes.Footnote => ((FootnotePayload)payload).Spans.ToPlainText(),
            _ => string.Empty,
        };

    private static string ExtractTablePlainText(TablePayload table)
    {
        var lines = new List<string>();
        if (table.Header is not null)
        {
            lines.Add(string.Join('\t', table.Header.Select(cell => cell.ToPlainText())));
        }

        foreach (var row in table.Rows)
        {
            lines.Add(string.Join('\t', row.Select(cell => cell.ToPlainText())));
        }

        return string.Join('\n', lines);
    }

    private static bool TryParseCalloutVariant(string? value, out CalloutVariant variant)
    {
        variant = value switch
        {
            "note" => CalloutVariant.Note,
            "tip" => CalloutVariant.Tip,
            "important" => CalloutVariant.Important,
            "warning" => CalloutVariant.Warning,
            "caution" => CalloutVariant.Caution,
            _ => default,
        };

        return value is "note" or "tip" or "important" or "warning" or "caution";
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

    private static bool TryParsePaletteColor(string? value, out PaletteColor color)
    {
        color = value switch
        {
            "primary" => PaletteColor.Primary,
            "info" => PaletteColor.Info,
            "success" => PaletteColor.Success,
            "warning" => PaletteColor.Warning,
            "danger" => PaletteColor.Danger,
            "muted" => PaletteColor.Muted,
            _ => default,
        };

        return value is "primary" or "info" or "success" or "warning" or "danger" or "muted";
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

    private static bool TryParseAlignment(string? value, out TableColumnAlignment alignment)
    {
        alignment = value switch
        {
            "none" => TableColumnAlignment.None,
            "left" => TableColumnAlignment.Left,
            "center" => TableColumnAlignment.Center,
            "right" => TableColumnAlignment.Right,
            _ => default,
        };

        return value is "none" or "left" or "center" or "right";
    }

    private static string FormatAlignment(TableColumnAlignment alignment) =>
        alignment switch
        {
            TableColumnAlignment.None => "none",
            TableColumnAlignment.Left => "left",
            TableColumnAlignment.Center => "center",
            TableColumnAlignment.Right => "right",
            _ => throw new ArgumentOutOfRangeException(nameof(alignment)),
        };
}
