using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal static class NotebookQueryExtensions
{
    public static IQueryable<Notebook> WhereMatchesSearch(this IQueryable<Notebook> notebooks, string? search)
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
            || (notebook.Description != null && EF.Functions.Like(notebook.Description, pattern, "\\")));
    }

    public static IQueryable<Notebook> OrderBySort(this IQueryable<Notebook> notebooks, NotebookSort? sort, NotebookListScope? scope = null)
        => sort switch
        {
            NotebookSort.CreatedDesc => notebooks
                .OrderByDescending(notebook => notebook.CreatedAtUtc)
                .ThenByDescending(notebook => notebook.Id),
            NotebookSort.TitleAsc => notebooks
                .OrderBy(notebook => notebook.Title)
                .ThenBy(notebook => notebook.Id),
            NotebookSort.UpdatedDesc => notebooks
                .OrderByDescending(notebook => notebook.UpdatedAtUtc)
                .ThenByDescending(notebook => notebook.Id),
            _ when scope == NotebookListScope.Trash => notebooks
                .OrderByDescending(notebook => notebook.TrashedAtUtc)
                .ThenByDescending(notebook => notebook.Id),
            _ => notebooks
                .OrderByDescending(notebook => notebook.UpdatedAtUtc)
                .ThenByDescending(notebook => notebook.Id),
        };
}
