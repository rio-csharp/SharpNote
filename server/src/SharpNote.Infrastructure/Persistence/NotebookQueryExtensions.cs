using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks;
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

    extension<T>(IQueryable<T> query)
    {
        public IOrderedQueryable<T> OrderByNotebookSort(
            NotebookSort? sort,
            Expression<Func<T, Notebook>> notebookSelector,
            Func<IQueryable<T>, IOrderedQueryable<T>> defaultOrder
        ) =>
            sort switch
            {
                NotebookSort.CreatedDesc => query
                    .OrderByDescending(Combine(notebookSelector, n => n.CreatedAtUtc))
                    .ThenByDescending(Combine(notebookSelector, n => n.Id)),
                NotebookSort.TitleAsc => query
                    .OrderBy(Combine(notebookSelector, n => n.Title))
                    .ThenBy(Combine(notebookSelector, n => n.Id)),
                NotebookSort.UpdatedDesc => query
                    .OrderByDescending(Combine(notebookSelector, n => n.UpdatedAtUtc))
                    .ThenByDescending(Combine(notebookSelector, n => n.Id)),
                _ => defaultOrder(query),
            };
    }

    private static Expression<Func<T, TProperty>> Combine<T, TProperty>(
        Expression<Func<T, Notebook>> first,
        Expression<Func<Notebook, TProperty>> second
    )
    {
        var parameter = first.Parameters[0];
        var body = new ParameterReplacer(second.Parameters[0], first.Body).Visit(second.Body)!;
        return Expression.Lambda<Func<T, TProperty>>(body, parameter);
    }

    private sealed class ParameterReplacer(ParameterExpression source, Expression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == source ? replacement : base.VisitParameter(node);
    }
}
