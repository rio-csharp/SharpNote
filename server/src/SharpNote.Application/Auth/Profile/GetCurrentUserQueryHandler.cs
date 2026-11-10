using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.Profile;

public sealed class GetCurrentUserQueryHandler(IUserRepository users)
    : IQueryHandler<GetCurrentUserQuery, Result<UserProfileResponse>>
{
    public async Task<Result<UserProfileResponse>> Handle(
        GetCurrentUserQuery query,
        CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(query.UserId, cancellationToken);

        if (user is null)
        {
            return Result.Failure<UserProfileResponse>(AuthErrors.UserNotFound);
        }

        return Result.Success(new UserProfileResponse(
            user.Id,
            user.UserName,
            user.Email,
            user.DisplayName,
            user.CreatedAtUtc));
    }
}
