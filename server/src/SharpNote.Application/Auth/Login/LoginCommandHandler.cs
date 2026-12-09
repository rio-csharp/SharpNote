using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Login;

public sealed class LoginCommandHandler(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IAccessTokenGenerator accessTokens,
    IRefreshTokenService refreshTokens
) : ICommandHandler<LoginCommand, Result<AuthSessionResponse>>
{
    private static string? _dummyPasswordHash;

    public async Task<Result<AuthSessionResponse>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var identifier = AuthInput.NormalizeIdentifier(command.Identifier);

        var user = await FindUserAsync(identifier, cancellationToken);
        var passwordHash = user?.PasswordHash ?? (_dummyPasswordHash ??= passwordHasher.Hash("DummyPassword"));
        var passwordVerified = passwordHasher.Verify(command.Password, passwordHash, out var needsRehash);

        if (user is null || !passwordVerified)
        {
            return Result.Failure<AuthSessionResponse>(AuthErrors.InvalidCredentials);
        }

        if (needsRehash)
        {
            user.ChangePasswordHash(passwordHasher.Hash(command.Password));
            users.UpdatePasswordHash(user);
        }

        var accessToken = accessTokens.Generate(user);
        var refreshToken = await refreshTokens.StartSessionAsync(user.Id, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(AuthSessionResponse.From(user, accessToken, refreshToken));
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
