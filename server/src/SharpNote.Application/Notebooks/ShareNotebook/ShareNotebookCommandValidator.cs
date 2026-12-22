using System.Text.RegularExpressions;
using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Notebooks.ShareNotebook;

public sealed partial class ShareNotebookCommandValidator : AbstractValidator<ShareNotebookCommand>
{
    public ShareNotebookCommandValidator()
    {
        RuleFor(command => command.NotebookId).NotEmpty();

        RuleFor(command => command.Recipient)
            .NotEmpty()
            .NoNulCharacters()
            .Must(IsValidUserName)
            .WithErrorCode(NotebookErrors.InvalidRecipient.Code)
            .WithMessage($"The recipient must be a valid username ({User.MinUserNameLength}-{User.MaxUserNameLength} characters).");
    }

    private static bool IsValidUserName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        return trimmed.Length is >= User.MinUserNameLength and <= User.MaxUserNameLength && UserNamePattern().IsMatch(trimmed);
    }

    [GeneratedRegex(@"^[A-Za-z0-9_-]+\z")]
    private static partial Regex UserNamePattern();
}
