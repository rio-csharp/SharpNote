using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SharpNote.Domain.Pages;

namespace SharpNote.Infrastructure.Persistence;

internal sealed partial class PageRepository
{
    private sealed record AncestorRow(Guid Id, Guid? ParentId, int Depth);

    private sealed record SubtreeIdRow(Guid Id, int Depth);

    public async Task<IReadOnlyList<Guid>> GetAncestorChainAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken)
    {
        var maxTraversalDepth = Page.MaxDepth + 1;
        var rows = await dbContext
            .Database.SqlQuery<AncestorRow>(
                $"""
                WITH RECURSIVE ancestors AS (
                    SELECT p."Id", p."ParentId", 1 AS "Depth"
                    FROM "Pages" p
                    WHERE p."NotebookId" = {notebookId}
                      AND p."Id" = {pageId}
                      AND p."TrashedAtUtc" IS NULL
                    UNION ALL
                    SELECT parent."Id", parent."ParentId", a."Depth" + 1
                    FROM ancestors a
                    JOIN "Pages" parent
                      ON parent."Id" = a."ParentId"
                     AND parent."NotebookId" = {notebookId}
                     AND parent."TrashedAtUtc" IS NULL
                    WHERE a."Depth" < {maxTraversalDepth}
                )
                SELECT "Id", "ParentId", "Depth"
                FROM ancestors
                ORDER BY "Depth"
                """
            )
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return [];
        }

        if (rows.Count > Page.MaxDepth || rows[^1].ParentId is not null)
        {
            logger.LogError(
                "Broken, cyclic, or over-depth ancestor chain detected for page {PageId} in notebook {NotebookId} (rows={RowCount}).",
                pageId,
                notebookId,
                rows.Count
            );
            throw new InvalidOperationException(
                $"Broken, cyclic, or over-depth ancestor chain for page {pageId} in notebook {notebookId}."
            );
        }

        return rows.Select(row => row.Id).ToList();
    }

    public async Task<int> GetSubtreeHeightAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken)
    {
        var maxTraversalDepth = Page.MaxDepth + 1;
        var heights = await dbContext
            .Database.SqlQuery<int>(
                $"""
                WITH RECURSIVE subtree AS (
                    SELECT p."Id", 1 AS "Depth"
                    FROM "Pages" p
                    WHERE p."NotebookId" = {notebookId}
                      AND p."Id" = {pageId}
                      AND p."TrashedAtUtc" IS NULL
                    UNION ALL
                    SELECT child."Id", s."Depth" + 1
                    FROM subtree s
                    JOIN "Pages" child
                      ON child."ParentId" = s."Id"
                     AND child."NotebookId" = {notebookId}
                     AND child."TrashedAtUtc" IS NULL
                    WHERE s."Depth" < {maxTraversalDepth}
                )
                SELECT COALESCE(MAX("Depth"), 0) AS "Value"
                FROM subtree
                """
            )
            .ToListAsync(cancellationToken);

        var maxHeight = heights.FirstOrDefault();
        if (maxHeight <= 0 || maxHeight > Page.MaxDepth)
        {
            logger.LogError(
                "Invalid or over-depth subtree height {Height} detected for page {PageId} in notebook {NotebookId}.",
                maxHeight,
                pageId,
                notebookId
            );
            throw new InvalidOperationException(
                $"Invalid or over-depth subtree height ({maxHeight}) for page {pageId} in notebook {notebookId}."
            );
        }

        return maxHeight;
    }

    public async Task<IReadOnlyList<Page>> ListActiveSubtreeAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken)
    {
        var maxTraversalDepth = Page.MaxDepth + 1;
        var rows = await dbContext
            .Database.SqlQuery<SubtreeIdRow>(
                $"""
                WITH RECURSIVE subtree AS (
                    SELECT p."Id", 1 AS "Depth"
                    FROM "Pages" p
                    WHERE p."NotebookId" = {notebookId}
                      AND p."Id" = {pageId}
                      AND p."TrashedAtUtc" IS NULL
                    UNION ALL
                    SELECT child."Id", s."Depth" + 1
                    FROM subtree s
                    JOIN "Pages" child
                      ON child."ParentId" = s."Id"
                     AND child."NotebookId" = {notebookId}
                     AND child."TrashedAtUtc" IS NULL
                    WHERE s."Depth" < {maxTraversalDepth}
                )
                SELECT "Id", "Depth"
                FROM subtree
                """
            )
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            logger.LogError("Active subtree root {PageId} was not found in notebook {NotebookId}.", pageId, notebookId);
            throw new InvalidOperationException($"Active subtree root {pageId} was not found in notebook {notebookId}.");
        }

        if (rows.Any(row => row.Depth > Page.MaxDepth))
        {
            logger.LogError(
                "Subtree depth exceeded {MaxDepth} for page {PageId} in notebook {NotebookId}.",
                Page.MaxDepth,
                pageId,
                notebookId
            );
            throw new InvalidOperationException($"Subtree depth exceeded {Page.MaxDepth} for page {pageId} in notebook {notebookId}.");
        }

        var subtreeIds = rows.Select(row => row.Id).ToList();
        return await dbContext
            .Pages.Where(page => page.NotebookId == notebookId && subtreeIds.Contains(page.Id))
            .ToListAsync(cancellationToken);
    }
}
