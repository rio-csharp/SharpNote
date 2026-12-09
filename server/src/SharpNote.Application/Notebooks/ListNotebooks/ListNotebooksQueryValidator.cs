using FluentValidation;

namespace SharpNote.Application.Notebooks.ListNotebooks;

public sealed class ListNotebooksQueryValidator : AbstractValidator<ListNotebooksQuery>
{
    public ListNotebooksQueryValidator()
    {
        RuleFor(query => query.Scope).IsInEnum();

        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1)
            .LessThanOrEqualTo(NotebookPaging.MaxPage);

        RuleFor(query => query.PageSize)
            .GreaterThanOrEqualTo(1)
            .LessThanOrEqualTo(NotebookPaging.MaxPageSize);

        RuleFor(query => query.Search)
            .Must(search => NotebookInput.NormalizeSearch(search) is not { } normalized || normalized.Length <= NotebookInput.MaxSearchLength)
            .WithMessage($"Search must be at most {NotebookInput.MaxSearchLength} characters.")
            .When(query => query.Search is not null);

        RuleFor(query => query.Sort)
            .Must(sort => sort is null || NotebookSortNames.TryParse(sort, out _))
            .WithErrorCode(NotebookErrors.InvalidSort.Code)
            .WithMessage(NotebookErrors.InvalidSort.Message);
    }
}
