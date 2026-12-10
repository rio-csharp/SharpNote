using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.CreateNotebook;

public sealed class CreateNotebookCommandValidator : AbstractValidator<CreateNotebookCommand>
{
    public CreateNotebookCommandValidator()
    {
        RuleFor(command => command.Title)
            .NotEmpty()
            .NoNulCharacters()
            .Must(title => !string.IsNullOrWhiteSpace(title) && NotebookInput.NormalizeTitle(title).Length <= Notebook.MaxTitleLength)
            .WithMessage($"Title must be at most {Notebook.MaxTitleLength} characters.");

        RuleFor(command => command.Description)
            .NoNulCharacters()
            .Must(description =>
                NotebookInput.NormalizeDescription(description) is not { } normalized || normalized.Length <= Notebook.MaxDescriptionLength
            )
            .WithMessage($"Description must be at most {Notebook.MaxDescriptionLength} characters.");

        RuleFor(command => command.Slug)
            .NotEmpty()
            .Must(slug => NotebookSlug.IsValid(NotebookInput.NormalizeSlug(slug)))
            .WithMessage("The URL slug may only contain letters, digits and single dashes.");

        RuleFor(command => command.Visibility)
            .Must(visibility => visibility is null || NotebookVisibilityNames.TryParse(visibility, out _))
            .WithErrorCode(NotebookErrors.InvalidVisibility.Code)
            .WithMessage(NotebookErrors.InvalidVisibility.Message);
    }
}
