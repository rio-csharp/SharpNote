using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Register;

public sealed class RegisterCommandHandler(IUserRepository users, IPasswordHasher passwordHasher, IAccessTokenGenerator accessTokens, IRefreshTokenService refreshTokens)
    : ICommandHandler<RegisterCommand, Result<AuthSessionResponse>>
{
    public async Task<Result<AuthSessionResponse>> Handle(RegisterCommand command, CancellationToken cancellationToken)
    {
        var email = AuthInput.NormalizeIdentifier(command.Email);
        var userName = AuthInput.NormalizeIdentifier(command.UserName);

        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            return Result.Failure<AuthSessionResponse>(AuthErrors.EmailAlreadyRegistered);
        }

        if (await users.UserNameExistsAsync(userName, cancellationToken))
        {
            return Result.Failure<AuthSessionResponse>(AuthErrors.UserNameTaken);
        }

        var user = User.Create(
            userName,
            email,
            AuthInput.NormalizeDisplayName(command.DisplayName),
            passwordHasher.Hash(command.Password));

        users.Add(user);

        var accessToken = accessTokens.Generate(user);
        var refreshToken = await refreshTokens.StartSessionAsync(user.Id, cancellationToken);

        // The user and their refresh token land in one commit, so a partial sign-up is impossible.
        var saveResult = await users.SaveChangesAsync(cancellationToken);

        if (saveResult == UserSaveResult.EmailConflict)
        {
            return Result.Failure<AuthSessionResponse>(AuthErrors.EmailAlreadyRegistered);
        }

        if (saveResult == UserSaveResult.UserNameConflict)
        {
            return Result.Failure<AuthSessionResponse>(AuthErrors.UserNameTaken);
        }

        return Result.Success(AuthSessionResponse.From(user, accessToken, refreshToken));
    }
}
