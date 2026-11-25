using FluentValidation;

namespace SharpNote.Application.Notebooks.RestoreNotebook;

public sealed class RestoreNotebookCommandValidator : AbstractValidator<RestoreNotebookCommand>
{
    public RestoreNotebookCommandValidator() => RuleFor(command => command.NotebookId).NotEmpty();
}
