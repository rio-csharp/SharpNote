using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;

public sealed class CreatePersonalAccessTokenCommandValidator : AbstractValidator<CreatePersonalAccessTokenCommand>
{
    public CreatePersonalAccessTokenCommandValidator()
    {
        RuleFor(command => command.Name)
            .NotEmpty()
            .NoNulCharacters()
            .Must(name => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= PersonalAccessToken.MaxNameLength)
            .WithMessage($"Name must be at most {PersonalAccessToken.MaxNameLength} characters.");

        RuleFor(command => command.Scope)
            .Must(scope => PersonalAccessTokenScopeNames.TryParse(scope, out _))
            .WithErrorCode(PersonalAccessTokenErrors.InvalidScope.Code)
            .WithMessage(PersonalAccessTokenErrors.InvalidScope.Message);
    }
}
