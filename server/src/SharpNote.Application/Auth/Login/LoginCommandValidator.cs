using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Login;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(command => command.Identifier).NotEmpty().MaximumLength(User.MaxEmailLength).NoNulCharacters();

        RuleFor(command => command.Password).NotEmpty().MaximumLength(128);
    }
}
