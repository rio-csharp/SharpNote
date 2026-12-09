using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Shared;

public static class CurrentUserResolver
{
    public static async Task<Result<User>> RequireAsync(
        ICurrentUserAccessor currentUser,
        IUserRepository users,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.UserId is not { } userId)
        {
            return Result.Failure<User>(AuthErrors.InvalidToken);
        }

        var user = await users.FindByIdAsync(userId, cancellationToken);

        return user is null ? Result.Failure<User>(AuthErrors.UserNotFound) : Result.Success(user);
    }
}
