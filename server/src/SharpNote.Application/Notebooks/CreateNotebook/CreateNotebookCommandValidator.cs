using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Primitives;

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

        RuleFor(command => command.Icon)
            .Must(EmojiIcon.IsValid)
            .WithErrorCode(NotebookErrors.InvalidIcon.Code)
            .WithMessage(NotebookErrors.InvalidIcon.Message);

        RuleFor(command => command.Slug)
            .NoNulCharacters()
            .Must(slug => string.IsNullOrWhiteSpace(slug) || NotebookSlug.IsValid(NotebookInput.NormalizeSlug(slug)))
            .WithMessage("The URL slug may only contain letters, digits and single dashes.");
    }
}
