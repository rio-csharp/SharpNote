using FluentValidation;

namespace SharpNote.Application.Notebooks.DisableNotebookAccessCode;

public sealed class DisableNotebookAccessCodeCommandValidator : AbstractValidator<DisableNotebookAccessCodeCommand>
{
    public DisableNotebookAccessCodeCommandValidator() => RuleFor(command => command.NotebookId).NotEmpty();
}
