using System.Text.Json;
using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Payloads;

internal static class BlockTableSerializer
{
    public static bool TryParse(JsonElement root, out TablePayload? payload, out Error? error)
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

        if (alignments.Count == 0 || alignments.Count > BlockPayloadSerializer.MaxTableColumns)
        {
            error = BlockErrors.InvalidPayload($"Table must have between 1 and {BlockPayloadSerializer.MaxTableColumns} columns.");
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

            if (!TryReadRow(headerEl, alignments.Count, out var parsedHeader, out error))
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
            if (rows.Count >= BlockPayloadSerializer.MaxTableRows)
            {
                error = BlockErrors.InvalidPayload($"Table cannot have more than {BlockPayloadSerializer.MaxTableRows} rows.");
                return false;
            }

            if (rowEl.ValueKind != JsonValueKind.Array || !TryReadRow(rowEl, alignments.Count, out var parsedRow, out error))
            {
                error ??= BlockErrors.InvalidPayload("Each table row must be an array of cells.");
                return false;
            }

            rows.Add(parsedRow!);
        }

        payload = new TablePayload(alignments, header, rows);
        return true;
    }

    public static void Write(Utf8JsonWriter writer, TablePayload table)
    {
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
                BlockMarkSerializer.WriteSpansArray(writer, cell);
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
                BlockMarkSerializer.WriteSpansArray(writer, cell);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }

    public static string ExtractPlainText(TablePayload table)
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

    private static bool TryReadRow(JsonElement rowEl, int expectedColumns, out IReadOnlyList<Spans>? cells, out Error? error)
    {
        cells = null;
        error = null;

        var list = new List<Spans>(expectedColumns);
        foreach (var cellEl in rowEl.EnumerateArray())
        {
            if (!BlockMarkSerializer.TryReadSpansArray(cellEl, out var cellSpans, out error))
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

    private static bool TryParseAlignment(string? value, out TableColumnAlignment alignment)
    {
        var parsed = value switch
        {
            "none" => TableColumnAlignment.None,
            "left" => TableColumnAlignment.Left,
            "center" => TableColumnAlignment.Center,
            "right" => TableColumnAlignment.Right,
            _ => (TableColumnAlignment?)null,
        };

        alignment = parsed ?? default;
        return parsed.HasValue;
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
