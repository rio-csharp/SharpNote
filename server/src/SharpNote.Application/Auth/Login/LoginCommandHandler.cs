using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Login;

public sealed class LoginCommandHandler(
    IUserRepository users,
    IPasswordHasher passwordHasher,
    IAccessTokenGenerator accessTokens)
    : ICommandHandler<LoginCommand, Result<LoginResponse>>
{
    private static string? _dummyPasswordHash;

    public async Task<Result<LoginResponse>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var identifier = AuthInput.NormalizeIdentifier(command.Identifier);

        var user = await FindUserAsync(identifier, cancellationToken);
        var passwordHash = user?.PasswordHash ?? (_dummyPasswordHash ??= passwordHasher.Hash("DummyPassword"));
        var passwordVerified = passwordHasher.Verify(command.Password, passwordHash);

        if (user is null || !passwordVerified)
        {
            return Result.Failure<LoginResponse>(AuthErrors.InvalidCredentials);
        }

        var accessToken = accessTokens.Generate(user);

        return Result.Success(new LoginResponse(accessToken.Value, accessToken.ExpiresAtUtc));
    }

    private Task<User?> FindUserAsync(string identifier, CancellationToken cancellationToken)
    {
        if (identifier.Contains('@'))
        {
            return users.FindByEmailAsync(identifier, cancellationToken);
        }

        return users.FindByUserNameAsync(identifier, cancellationToken);
    }
}
