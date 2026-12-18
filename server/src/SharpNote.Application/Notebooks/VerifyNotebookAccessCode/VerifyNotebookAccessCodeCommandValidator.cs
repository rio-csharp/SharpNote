using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.VerifyNotebookAccessCode;

public sealed class VerifyNotebookAccessCodeCommandValidator : AbstractValidator<VerifyNotebookAccessCodeCommand>
{
    public const int MaxCodeLength = NotebookInput.MaxAccessCodeLength;

    public VerifyNotebookAccessCodeCommandValidator()
    {
        RuleFor(command => command.UserName).NotEmpty().MaximumLength(User.MaxUserNameLength).NoNulCharacters();

        RuleFor(command => command.Slug).NotEmpty().MaximumLength(NotebookSlug.MaxLength).NoNulCharacters();

        RuleFor(command => command.Code).NotEmpty().MaximumLength(MaxCodeLength);
    }
}
