using FluentValidation;

namespace SharpNote.Application.Notebooks.ListSharedNotebooks;

public sealed class ListSharedNotebooksQueryValidator : AbstractValidator<ListSharedNotebooksQuery>
{
    public ListSharedNotebooksQueryValidator() => this.ApplyNotebookListRules(q => q.Page, q => q.PageSize, q => q.Search, q => q.Sort);
}
