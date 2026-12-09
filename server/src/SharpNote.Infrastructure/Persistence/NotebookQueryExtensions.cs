using Microsoft.EntityFrameworkCore;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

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
                .Replace("_", "\\_", StringComparison.Ordinal)
                .Replace("[", "\\[", StringComparison.Ordinal);

            var pattern = $"%{escaped}%";

            return notebooks.Where(notebook =>
                EF.Functions.Like(notebook.Title, pattern, "\\")
                || (notebook.Description != null && EF.Functions.Like(notebook.Description, pattern, "\\"))
            );
        }
    }
}
