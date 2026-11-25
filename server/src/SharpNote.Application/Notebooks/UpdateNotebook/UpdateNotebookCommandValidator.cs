using FluentValidation;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.UpdateNotebook;

public sealed class UpdateNotebookCommandValidator : AbstractValidator<UpdateNotebookCommand>
{
    public UpdateNotebookCommandValidator()
    {
        RuleFor(command => command.NotebookId).NotEmpty();

        RuleFor(command => command.Title)
            .NotEmpty()
            .MaximumLength(Notebook.MaxTitleLength);

        RuleFor(command => command.Description)
            .MaximumLength(Notebook.MaxDescriptionLength);
    }
}
