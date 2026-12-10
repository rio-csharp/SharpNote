using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Register;

public sealed class RegisterCommandValidator : AbstractValidator<RegisterCommand>
{
    public RegisterCommandValidator()
    {
        RuleFor(command => command.Email == null ? null : command.Email.Trim())
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(User.MaxEmailLength)
            .NoNulCharacters()
            .OverridePropertyName(nameof(RegisterCommand.Email));

        RuleFor(command => command.UserName).NotEmpty().Length(User.MinUserNameLength, User.MaxUserNameLength).Matches(@"^[A-Za-z0-9_]+\z");

        RuleFor(command => command.DisplayName == null ? null : command.DisplayName.Trim())
            .NotEmpty()
            .MaximumLength(User.MaxDisplayNameLength)
            .NoNulCharacters()
            .OverridePropertyName(nameof(RegisterCommand.DisplayName));

        RuleFor(command => command.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
    }
}
