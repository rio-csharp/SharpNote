using FluentValidation;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.RenameNotebook;

public sealed class RenameNotebookCommandValidator : AbstractValidator<RenameNotebookCommand>
{
    public RenameNotebookCommandValidator()
    {
        RuleFor(command => command.NotebookId).NotEmpty();

        RuleFor(command => command.Slug)
            .NotEmpty()
            .Must(slug => NotebookSlug.IsValid(NotebookInput.NormalizeSlug(slug)))
            .WithMessage("The URL slug may only contain letters, digits and single dashes.");
    }
}
