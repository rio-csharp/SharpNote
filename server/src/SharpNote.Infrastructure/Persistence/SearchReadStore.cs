using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Search.Abstractions;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class SearchReadStore(SharpNoteDbContext dbContext) : ISearchReadStore
{
    private const int MaxBlockHitsPerPage = 2;

    public Task<IReadOnlyList<SearchHitData>> SearchNotebookAsync(
        Guid notebookId,
        string query,
        bool includeArchived,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var notebooks = dbContext.Notebooks.AsNoTracking().Where(n => n.Id == notebookId && n.TrashedAtUtc == null);
        return ExecuteSearchAsync(notebooks, query, includeArchived, limit, cancellationToken);
    }

    public Task<IReadOnlyList<SearchHitData>> SearchAccessibleAsync(
        Guid userId,
        string query,
        bool includeArchived,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var sharedNotebookIds = dbContext
            .NotebookShares.AsNoTracking()
            .Where(share => share.RecipientId == userId)
            .Select(share => share.NotebookId);

        var notebooks = dbContext
            .Notebooks.AsNoTracking()
            .Where(n => n.TrashedAtUtc == null && (n.OwnerId == userId || sharedNotebookIds.Contains(n.Id)));

        return ExecuteSearchAsync(notebooks, query, includeArchived, limit, cancellationToken);
    }

    private async Task<IReadOnlyList<SearchHitData>> ExecuteSearchAsync(
        IQueryable<Notebook> notebooks,
        string query,
        bool includeArchived,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var pattern = BuildLikePattern(query);

        var pages = dbContext.Pages.AsNoTracking().Where(p => p.TrashedAtUtc == null);
        if (!includeArchived)
        {
            pages = pages.Where(p => !p.IsArchived);
        }

        var titleHits = await (
            from notebook in notebooks
            join owner in dbContext.Users.AsNoTracking() on notebook.OwnerId equals owner.Id
            join page in pages on notebook.Id equals page.NotebookId
            where EF.Functions.Like(page.Title, pattern, "\\")
            orderby page.UpdatedAtUtc descending, page.Id descending
            select new SearchHitData(
                notebook.Id,
                notebook.Title,
                notebook.Slug,
                owner.UserName,
                page.Id,
                page.Slug,
                page.Title,
                page.Kind,
                page.IsArchived,
                null,
                null,
                page.Title,
                page.UpdatedAtUtc
            )
        )
            .Take(limit)
            .ToListAsync(cancellationToken);

        var remaining = limit - titleHits.Count;
        if (remaining <= 0)
        {
            return titleHits;
        }

        var blockHits = await (
            from notebook in notebooks
            join owner in dbContext.Users.AsNoTracking() on notebook.OwnerId equals owner.Id
            join page in pages on notebook.Id equals page.NotebookId
            where page.Kind == PageKind.Document
            from block in dbContext
                .Blocks.AsNoTracking()
                .Where(b => b.PageId == page.Id && EF.Functions.Like(b.PlainText, pattern, "\\"))
                .OrderByDescending(b => b.UpdatedAtUtc)
                .ThenByDescending(b => b.Id)
                .Take(MaxBlockHitsPerPage)
            orderby block.UpdatedAtUtc descending, block.Id descending
            select new SearchHitData(
                notebook.Id,
                notebook.Title,
                notebook.Slug,
                owner.UserName,
                page.Id,
                page.Slug,
                page.Title,
                page.Kind,
                page.IsArchived,
                block.Id,
                block.Type,
                block.PlainText,
                block.UpdatedAtUtc
            )
        )
            .Take(remaining)
            .ToListAsync(cancellationToken);

        var combined = new List<SearchHitData>(titleHits.Count + blockHits.Count);
        combined.AddRange(titleHits);
        combined.AddRange(blockHits);
        return combined;
    }

    private static string BuildLikePattern(string query)
    {
        var escaped = query
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal);

        return $"%{escaped}%";
    }
}
