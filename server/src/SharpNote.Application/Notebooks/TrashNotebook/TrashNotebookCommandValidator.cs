using FluentValidation;

namespace SharpNote.Application.Notebooks.TrashNotebook;

public sealed class TrashNotebookCommandValidator : AbstractValidator<TrashNotebookCommand>
{
    public TrashNotebookCommandValidator() => RuleFor(command => command.NotebookId).NotEmpty();
}
