using FluentValidation;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.CreateNotebook;

public sealed class CreateNotebookCommandValidator : AbstractValidator<CreateNotebookCommand>
{
    public CreateNotebookCommandValidator()
    {
        RuleFor(command => command.Title)
            .NotEmpty()
            .MaximumLength(Notebook.MaxTitleLength);

        RuleFor(command => command.Description)
            .MaximumLength(Notebook.MaxDescriptionLength);

        RuleFor(command => command.Slug)
            .NotEmpty()
            .Must(slug => NotebookSlug.IsValid(NotebookInput.NormalizeSlug(slug)))
            .WithMessage("The URL slug may only contain letters, digits and single dashes.");

        RuleFor(command => command.Visibility)
            .Must(visibility => visibility is null || NotebookVisibilityNames.TryParse(visibility, out _))
            .WithMessage("The visibility must be either 'private' or 'public'.");
    }
}
