using FluentValidation;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Notebooks.ShareNotebook;

public sealed class ShareNotebookCommandValidator : AbstractValidator<ShareNotebookCommand>
{
    public ShareNotebookCommandValidator()
    {
        RuleFor(command => command.NotebookId).NotEmpty();

        RuleFor(command => command.UserName)
            .NotEmpty()
            .MaximumLength(User.MaxUserNameLength);
    }
}
