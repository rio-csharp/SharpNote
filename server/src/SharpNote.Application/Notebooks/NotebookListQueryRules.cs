using System.Linq.Expressions;
using FluentValidation;
using SharpNote.Application.Common;

namespace SharpNote.Application.Notebooks;

internal static class NotebookListQueryRules
{
    public static void ApplyNotebookListRules<T>(
        this AbstractValidator<T> validator,
        Expression<Func<T, int>> page,
        Expression<Func<T, int>> pageSize,
        Expression<Func<T, string?>> search,
        Expression<Func<T, string?>> sort
    )
    {
        validator.RuleFor(page).GreaterThanOrEqualTo(1).LessThanOrEqualTo(Paging.MaxPage);

        validator.RuleFor(pageSize).GreaterThanOrEqualTo(1).LessThanOrEqualTo(Paging.MaxPageSize);

        var compiledSearch = search.Compile();
        validator
            .RuleFor(search)
            .NoNulCharacters()
            .Must(value => NotebookInput.NormalizeSearch(value) is not { } normalized || normalized.Length <= NotebookInput.MaxSearchLength)
            .WithMessage($"Search must be at most {NotebookInput.MaxSearchLength} characters.")
            .When(query => compiledSearch(query) is not null);

        validator
            .RuleFor(sort)
            .Must(value => value is null || NotebookSortNames.TryParse(value, out _))
            .WithErrorCode(NotebookErrors.InvalidSort.Code)
            .WithMessage(NotebookErrors.InvalidSort.Message);
    }
}
