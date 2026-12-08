using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Register;

public sealed class RegisterCommandHandler(IUserRepository users, INotebookShareRepository shares, IUnitOfWork unitOfWork, TimeProvider timeProvider, IRegistrationPolicy registration, IPasswordHasher passwordHasher, IAccessTokenGenerator accessTokens, IRefreshTokenService refreshTokens)
    : ICommandHandler<RegisterCommand, Result<AuthSessionResponse>>
{
    public async Task<Result<AuthSessionResponse>> Handle(RegisterCommand command, CancellationToken cancellationToken)
    {
        if (!registration.AllowsNewUsers)
        {
            return Result.Failure<AuthSessionResponse>(AuthErrors.RegistrationDisabled);
        }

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
            passwordHasher.Hash(command.Password),
            timeProvider.GetUtcNow());

        users.Add(user);
        await ClaimPendingSharesAsync(user, cancellationToken);

        var accessToken = accessTokens.Generate(user);
        var refreshToken = await refreshTokens.StartSessionAsync(user.Id, cancellationToken);

        try
        {
            // The user and their refresh token land in one commit, so a partial sign-up is impossible.
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            return Result.Failure<AuthSessionResponse>(await ConflictAsync(email, userName, cancellationToken));
        }

        return Result.Success(AuthSessionResponse.From(user, accessToken, refreshToken));
    }

    private async Task ClaimPendingSharesAsync(User user, CancellationToken cancellationToken)
    {
        var pending = await shares.ListPendingAsync([user.UserName, user.Email], cancellationToken);

        foreach (var group in pending.GroupBy(share => share.NotebookId))
        {
            // A user can be invited by both username and email before registering; merge into one grant.
            var kept = group.OrderBy(share => share.GrantedAtUtc).First();
            var role = group.Max(share => share.Role);

            kept.Claim(user.Id);
            kept.ChangeRole(role);

            foreach (var duplicate in group.Where(share => share != kept))
            {
                shares.Remove(duplicate);
            }
        }
    }

    private async Task<Error> ConflictAsync(string email, string userName, CancellationToken cancellationToken)
    {
        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            return AuthErrors.EmailAlreadyRegistered;
        }

        if (await users.UserNameExistsAsync(userName, cancellationToken))
        {
            return AuthErrors.UserNameTaken;
        }

        return Error.Conflict("conflict", "The request conflicts with an existing resource.");
    }
}
