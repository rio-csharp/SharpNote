using FluentValidation;

namespace SharpNote.Application.Notebooks.ChangeNotebookVisibility;

public sealed class ChangeNotebookVisibilityCommandValidator : AbstractValidator<ChangeNotebookVisibilityCommand>
{
    public ChangeNotebookVisibilityCommandValidator()
    {
        RuleFor(command => command.NotebookId).NotEmpty();

        RuleFor(command => command.Visibility)
            .NotEmpty()
            .Must(visibility => NotebookVisibilityNames.TryParse(visibility, out _))
            .WithErrorCode(NotebookErrors.InvalidVisibility.Code)
            .WithMessage(NotebookErrors.InvalidVisibility.Message);
    }
}
