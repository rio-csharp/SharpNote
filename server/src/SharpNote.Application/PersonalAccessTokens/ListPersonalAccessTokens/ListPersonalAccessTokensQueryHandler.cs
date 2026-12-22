using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.PersonalAccessTokens.Abstractions;

namespace SharpNote.Application.PersonalAccessTokens.ListPersonalAccessTokens;

public sealed class ListPersonalAccessTokensQueryHandler(
    ICurrentUserService currentUser,
    IPersonalAccessTokenRepository tokens,
    TimeProvider timeProvider
) : IQueryHandler<ListPersonalAccessTokensQuery, Result<IReadOnlyList<PersonalAccessTokenResponse>>>
{
    public async Task<Result<IReadOnlyList<PersonalAccessTokenResponse>>> Handle(
        ListPersonalAccessTokensQuery query,
        CancellationToken cancellationToken
    )
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var items = await tokens.ListActiveByUserAsync(user.Value!.Id, timeProvider.GetUtcNow(), cancellationToken);
        IReadOnlyList<PersonalAccessTokenResponse> response = items.Select(PersonalAccessTokenResponse.From).ToArray();
        return Result.Success(response);
    }
}
