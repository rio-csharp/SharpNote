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
    }
}
