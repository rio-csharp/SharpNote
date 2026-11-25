using FluentValidation;

namespace SharpNote.Application.Notebooks.ListPublicNotebooks;

public sealed class ListPublicNotebooksQueryValidator : AbstractValidator<ListPublicNotebooksQuery>
{
    public ListPublicNotebooksQueryValidator()
    {
        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1)
            .LessThanOrEqualTo(NotebookPaging.MaxPage);

        RuleFor(query => query.PageSize)
            .GreaterThanOrEqualTo(1)
            .LessThanOrEqualTo(NotebookPaging.MaxPageSize);
    }
}
