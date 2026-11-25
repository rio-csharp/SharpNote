using FluentValidation;

namespace SharpNote.Application.Notebooks.GetNotebookAccessCode;

public sealed class GetNotebookAccessCodeQueryValidator : AbstractValidator<GetNotebookAccessCodeQuery>
{
    public GetNotebookAccessCodeQueryValidator() => RuleFor(query => query.NotebookId).NotEmpty();
}
