using FluentValidation;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Register;

public sealed class RegisterCommandValidator : AbstractValidator<RegisterCommand>
{
    public RegisterCommandValidator()
    {
        RuleFor(command => command.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(User.MaxEmailLength);

        RuleFor(command => command.UserName)
            .NotEmpty()
            .Length(3, User.MaxUserNameLength)
            .Matches("^[A-Za-z0-9_]+$");

        RuleFor(command => command.DisplayName)
            .NotEmpty()
            .MaximumLength(User.MaxDisplayNameLength);

        RuleFor(command => command.Password)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(128);
    }
}
