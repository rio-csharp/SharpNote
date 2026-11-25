using FluentValidation;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.VerifyNotebookAccessCode;

public sealed class VerifyNotebookAccessCodeCommandValidator : AbstractValidator<VerifyNotebookAccessCodeCommand>
{
    public const int MaxCodeLength = 4 * NotebookAccessCodeFormat.Length;

    public VerifyNotebookAccessCodeCommandValidator()
    {
        RuleFor(command => command.UserName).NotEmpty();

        RuleFor(command => command.Slug).NotEmpty();

        RuleFor(command => command.Code)
            .NotEmpty()
            .MaximumLength(MaxCodeLength);
    }
}
