using FluentValidation;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Login;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(command => command.Identifier)
            .NotEmpty()
            .MaximumLength(User.MaxEmailLength);

        RuleFor(command => command.Password)
            .NotEmpty()
            .MaximumLength(128);
    }
}
