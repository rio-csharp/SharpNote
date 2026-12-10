using FluentValidation;

namespace SharpNote.Application.Notebooks.ListPublicNotebooks;

public sealed class ListPublicNotebooksQueryValidator : AbstractValidator<ListPublicNotebooksQuery>
{
    public ListPublicNotebooksQueryValidator() => this.ApplyNotebookListRules(q => q.Page, q => q.PageSize, q => q.Search, q => q.Sort);
}
