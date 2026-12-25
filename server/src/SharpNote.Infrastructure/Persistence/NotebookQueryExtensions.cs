using Microsoft.EntityFrameworkCore;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookWithActivity
{
    public required Notebook Notebook { get; init; }

    public required DateTimeOffset LastActivityAtUtc { get; init; }
}

internal static class NotebookQueryExtensions
{
    extension(IQueryable<Notebook> notebooks)
    {
        public IQueryable<Notebook> WhereMatchesSearch(string? search)
        {
            if (string.IsNullOrWhiteSpace(search))
            {
                return notebooks;
            }

            var escaped = search
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal);

            var pattern = $"%{escaped}%";

            return notebooks.Where(notebook =>
                EF.Functions.ILike(notebook.Title, pattern, "\\")
                || (notebook.Description != null && EF.Functions.ILike(notebook.Description, pattern, "\\"))
            );
        }

        public IQueryable<NotebookWithActivity> WithLastActivity(SharpNoteDbContext dbContext)
        {
            var notebookIds = notebooks.Select(notebook => notebook.Id);
            var latestPages = dbContext
                .Pages.Where(page => page.TrashedAtUtc == null && notebookIds.Contains(page.NotebookId))
                .GroupBy(page => page.NotebookId)
                .Select(group => new { NotebookId = group.Key, UpdatedAtUtc = group.Max(page => page.UpdatedAtUtc) });

            return from notebook in notebooks
                join latestPage in latestPages on notebook.Id equals latestPage.NotebookId into pageGroups
                from latestPage in pageGroups.DefaultIfEmpty()
                let latestPageAtUtc = (DateTimeOffset?)latestPage.UpdatedAtUtc
                let lastActivityAtUtc = latestPageAtUtc != null && latestPageAtUtc.Value > notebook.UpdatedAtUtc
                    ? latestPageAtUtc.Value
                    : notebook.UpdatedAtUtc
                select new NotebookWithActivity { Notebook = notebook, LastActivityAtUtc = lastActivityAtUtc };
        }
    }
}
