using FluentValidation;

namespace SharpNote.Application.Notebooks.ListNotebookShares;

public sealed class ListNotebookSharesQueryValidator : AbstractValidator<ListNotebookSharesQuery>
{
    public ListNotebookSharesQueryValidator() => RuleFor(query => query.NotebookId).NotEmpty();
}
