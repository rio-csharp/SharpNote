using Markdig.Extensions.Tables;
using Markdig.Syntax;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Blocks.Shared;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Markdown;

internal static class MarkdownTableConverter
{
    public static bool TryConvert(Table table, MarkdownImportContext context, out ImportedBlock? result)
    {
        result = null;

        var columnCount = table.ColumnDefinitions.Count;
        if (columnCount == 0)
        {
            return false;
        }

        if (columnCount > BlockPayloadSerializer.MaxTableColumns)
        {
            context.SetError(BlockErrors.InvalidPayload($"Table cannot have more than {BlockPayloadSerializer.MaxTableColumns} columns."));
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
                        context.SetError(
                            BlockErrors.InvalidPayload($"Table cannot have more than {BlockPayloadSerializer.MaxTableColumns} columns.")
                        );
                        return false;
                    }

                    cells.Add(ConvertCell(cell));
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
                    context.SetError(
                        BlockErrors.InvalidPayload($"Table cannot have more than {BlockPayloadSerializer.MaxTableRows} rows.")
                    );
                    return false;
                }

                rows.Add(cells);
            }
        }

        result = MarkdownImportContext.Make(BlockTypes.Table, new TablePayload(alignments, header, rows));
        return true;
    }

    private static Spans ConvertCell(TableCell cell)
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

                collected.AddRange(
                    MarkdownInlineConverter.ConvertInlines(paragraph.Inline, new InlineWalkOptions(InTableCell: true)).Items
                );
                first = false;
            }
        }

        return Spans.Create(collected);
    }
}
