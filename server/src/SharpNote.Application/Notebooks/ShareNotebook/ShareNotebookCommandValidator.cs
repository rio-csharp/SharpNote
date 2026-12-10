using System.Text.RegularExpressions;
using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.ShareNotebook;

public sealed partial class ShareNotebookCommandValidator : AbstractValidator<ShareNotebookCommand>
{
    public ShareNotebookCommandValidator()
    {
        RuleFor(command => command.NotebookId).NotEmpty();

        RuleFor(command => command.Recipient)
            .NotEmpty()
            .NoNulCharacters()
            .Must(IsValidShareRecipient)
            .WithMessage(
                $"The recipient must be a valid username or email address of at most {NotebookShare.MaxRecipientIdentifierLength} characters."
            );

        RuleFor(command => command.Role)
            .NotEmpty()
            .Must(role => NotebookRoleNames.TryParse(role, out _))
            .WithErrorCode(NotebookErrors.InvalidRole.Code)
            .WithMessage(NotebookErrors.InvalidRole.Message);
    }

    private static bool IsValidShareRecipient(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > NotebookShare.MaxRecipientIdentifierLength || trimmed.Any(char.IsWhiteSpace))
        {
            return false;
        }

        return trimmed.Contains('@')
            ? EmailPattern().IsMatch(trimmed)
            : trimmed.Length is >= User.MinUserNameLength and <= User.MaxUserNameLength && UserNamePattern().IsMatch(trimmed);
    }

    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+\z")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_-]+\z")]
    private static partial Regex UserNamePattern();
}
