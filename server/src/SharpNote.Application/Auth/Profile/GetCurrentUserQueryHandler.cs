using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.Profile;

public sealed class GetCurrentUserQueryHandler(ICurrentUserAccessor currentUser, IUserRepository users)
    : IQueryHandler<GetCurrentUserQuery, Result<UserProfileResponse>>
{
    public async Task<Result<UserProfileResponse>> Handle(GetCurrentUserQuery query, CancellationToken cancellationToken)
    {
        var user = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);

        return user.IsSuccess
            ? Result.Success(UserProfileResponse.From(user.Value!))
            : Result.Failure<UserProfileResponse>(user.Error!);
    }
}
