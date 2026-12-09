using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Shared;

internal sealed class CurrentUserService(ICurrentUserAccessor currentUser, IUserRepository users) : ICurrentUserService
{
    public async Task<Result<User>> RequireAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return AuthErrors.InvalidToken;
        }

        var user = await users.FindByIdAsync(userId, cancellationToken);

        return user is null ? AuthErrors.UserNotFound : Result.Success(user);
    }

    public async Task<Result<User?>> ResolveOptionalAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is null)
        {
            return Result.Success<User?>(null);
        }

        var required = await RequireAsync(cancellationToken);
        return required.IsSuccess ? Result.Success<User?>(required.Value) : required.Error;
    }
}
