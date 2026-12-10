using FluentValidation;
using SharpNote.Application.Common;

namespace SharpNote.Application.Notebooks.VerifyNotebookAccessCode;

public sealed class VerifyNotebookAccessCodeCommandValidator : AbstractValidator<VerifyNotebookAccessCodeCommand>
{
    public const int MaxCodeLength = NotebookInput.MaxAccessCodeLength;

    public VerifyNotebookAccessCodeCommandValidator()
    {
        RuleFor(command => command.UserName).NotEmpty().NoNulCharacters();

        RuleFor(command => command.Slug).NotEmpty().NoNulCharacters();

        RuleFor(command => command.Code).NotEmpty().MaximumLength(MaxCodeLength);
    }
}
