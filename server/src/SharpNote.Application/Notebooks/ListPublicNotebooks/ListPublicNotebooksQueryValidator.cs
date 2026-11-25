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

        RuleFor(query => query.Search)
            .MaximumLength(NotebookInput.MaxSearchLength)
            .When(query => query.Search is not null);

        RuleFor(query => query.Sort)
            .Must(sort => sort is null || NotebookSortNames.TryParse(sort, out _))
            .WithMessage("The sort must be one of 'updated_desc', 'created_desc' or 'title_asc'.");
    }
}
