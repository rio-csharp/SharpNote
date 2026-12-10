using FluentValidation;

namespace SharpNote.Application.Notebooks.ListNotebooks;

public sealed class ListNotebooksQueryValidator : AbstractValidator<ListNotebooksQuery>
{
    public ListNotebooksQueryValidator()
    {
        RuleFor(query => query.Scope).IsInEnum();
        this.ApplyNotebookListRules(q => q.Page, q => q.PageSize, q => q.Search, q => q.Sort);
    }
}
