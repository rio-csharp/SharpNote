using FluentValidation;

namespace SharpNote.Application.Notebooks.GetNotebook;

public sealed class GetNotebookQueryValidator : AbstractValidator<GetNotebookQuery>
{
    public GetNotebookQueryValidator() => RuleFor(query => query.NotebookId).NotEmpty();
}
