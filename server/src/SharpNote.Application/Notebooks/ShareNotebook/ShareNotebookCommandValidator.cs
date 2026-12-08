using FluentValidation;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.ShareNotebook;

public sealed class ShareNotebookCommandValidator : AbstractValidator<ShareNotebookCommand>
{
    public ShareNotebookCommandValidator()
    {
        RuleFor(command => command.NotebookId).NotEmpty();

        RuleFor(command => command.Recipient)
            .NotEmpty()
            .MaximumLength(NotebookShare.MaxRecipientIdentifierLength);
    }
}
