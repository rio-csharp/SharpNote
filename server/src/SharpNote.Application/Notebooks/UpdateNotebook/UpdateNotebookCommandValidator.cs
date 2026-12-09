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
            .Must(title => !string.IsNullOrWhiteSpace(title) && NotebookInput.NormalizeTitle(title).Length <= Notebook.MaxTitleLength)
            .WithMessage($"Title must be at most {Notebook.MaxTitleLength} characters.");

        RuleFor(command => command.Description)
            .Must(description =>
                NotebookInput.NormalizeDescription(description) is not { } normalized || normalized.Length <= Notebook.MaxDescriptionLength
            )
            .WithMessage($"Description must be at most {Notebook.MaxDescriptionLength} characters.");
    }
}
