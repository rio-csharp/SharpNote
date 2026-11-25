using FluentValidation;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Notebooks.RevokeNotebookShare;

public sealed class RevokeNotebookShareCommandValidator : AbstractValidator<RevokeNotebookShareCommand>
{
    public RevokeNotebookShareCommandValidator()
    {
        RuleFor(command => command.NotebookId).NotEmpty();

        RuleFor(command => command.UserName)
            .NotEmpty()
            .MaximumLength(User.MaxUserNameLength);
    }
}
