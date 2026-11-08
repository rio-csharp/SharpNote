using System.Net.Mail;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Register;

public sealed class RegisterCommandHandler(IUserRepository users, IPasswordHasher passwordHasher)
    : ICommandHandler<RegisterCommand, Result<RegisterResponse>>
{
    private const int MinimumPasswordLength = 8;
    private const int MinimumUserNameLength = 3;

    public async Task<Result<RegisterResponse>> Handle(RegisterCommand command, CancellationToken cancellationToken)
    {
        var input = RegisterInput.From(command);

        if (Validate(input) is { } error)
        {
            return Result.Failure<RegisterResponse>(error);
        }

        if (await users.EmailExistsAsync(input.Email, cancellationToken))
        {
            return Result.Failure<RegisterResponse>(AuthErrors.EmailAlreadyRegistered);
        }

        if (await users.UserNameExistsAsync(input.UserName, cancellationToken))
        {
            return Result.Failure<RegisterResponse>(AuthErrors.UserNameTaken);
        }

        var user = User.Create(
            input.UserName,
            input.Email,
            input.DisplayName,
            passwordHasher.Hash(input.Password));

        users.Add(user);
        await users.SaveChangesAsync(cancellationToken);

        return Result.Success(new RegisterResponse(
            user.Id,
            user.UserName,
            user.Email,
            user.DisplayName,
            user.CreatedAtUtc));
    }

    private static Error? Validate(RegisterInput input)
    {
        if (!IsValidEmail(input.Email))
        {
            return AuthErrors.InvalidEmail;
        }

        if (!IsValidUserName(input.UserName))
        {
            return AuthErrors.InvalidUserName;
        }

        if (input.DisplayName.Length is 0 or > User.MaxDisplayNameLength)
        {
            return AuthErrors.InvalidDisplayName;
        }

        if (input.Password.Length < MinimumPasswordLength)
        {
            return AuthErrors.WeakPassword;
        }

        return null;
    }

    private static bool IsValidEmail(string email)
        => email.Length <= User.MaxEmailLength && MailAddress.TryCreate(email, out _);

    private static bool IsValidUserName(string userName)
        => userName.Length is >= MinimumUserNameLength and <= User.MaxUserNameLength
            && userName.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

    private sealed record RegisterInput(string UserName, string Email, string DisplayName, string Password)
    {
        public static RegisterInput From(RegisterCommand command) => new(
            command.UserName?.Trim() ?? string.Empty,
            command.Email?.Trim().ToLowerInvariant() ?? string.Empty,
            command.DisplayName?.Trim() ?? string.Empty,
            command.Password ?? string.Empty);
    }
}
