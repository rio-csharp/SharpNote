using FluentValidation;

namespace SharpNote.Application.Notebooks.IssueNotebookAccessCode;

public sealed class IssueNotebookAccessCodeCommandValidator : AbstractValidator<IssueNotebookAccessCodeCommand>
{
    public IssueNotebookAccessCodeCommandValidator() => RuleFor(command => command.NotebookId).NotEmpty();
}
