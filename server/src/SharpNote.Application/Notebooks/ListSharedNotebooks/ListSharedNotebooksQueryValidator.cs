using FluentValidation;

namespace SharpNote.Application.Notebooks.ListSharedNotebooks;

public sealed class ListSharedNotebooksQueryValidator : AbstractValidator<ListSharedNotebooksQuery>
{
    public ListSharedNotebooksQueryValidator()
    {
        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1)
            .LessThanOrEqualTo(NotebookPaging.MaxPage);

        RuleFor(query => query.PageSize)
            .GreaterThanOrEqualTo(1)
            .LessThanOrEqualTo(NotebookPaging.MaxPageSize);
    }
}
