using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.Profile;

public sealed class GetCurrentUserQueryHandler(ICurrentUserService currentUser)
    : IQueryHandler<GetCurrentUserQuery, Result<UserProfileResponse>>
{
    public async Task<Result<UserProfileResponse>> Handle(GetCurrentUserQuery query, CancellationToken cancellationToken)
    {
        var user = await currentUser.RequireAsync(cancellationToken);

        return user.IsSuccess ? Result.Success(UserProfileResponse.From(user.Value!)) : user.Error;
    }
}
