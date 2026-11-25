using FluentValidation;

namespace SharpNote.Application.Notebooks.DeleteNotebook;

public sealed class DeleteNotebookCommandValidator : AbstractValidator<DeleteNotebookCommand>
{
    public DeleteNotebookCommandValidator() => RuleFor(command => command.NotebookId).NotEmpty();
}
