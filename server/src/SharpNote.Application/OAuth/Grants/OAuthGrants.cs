using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;

namespace SharpNote.Application.OAuth.Grants;

public sealed record OAuthGrantResponse(
    Guid FamilyId,
    string ClientId,
    string ClientName,
    IReadOnlyList<string> Scopes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc
);

public sealed record ListOAuthGrantsQuery : IQuery<Result<IReadOnlyList<OAuthGrantResponse>>>;

public sealed record RevokeOAuthGrantCommand(Guid FamilyId) : ICommand<Result>;

public sealed class ListOAuthGrantsQueryHandler(
    ICurrentUserService currentUser,
    IOAuthRefreshTokenStore refreshTokenStore,
    TimeProvider timeProvider
) : IQueryHandler<ListOAuthGrantsQuery, Result<IReadOnlyList<OAuthGrantResponse>>>
{
    public async Task<Result<IReadOnlyList<OAuthGrantResponse>>> Handle(ListOAuthGrantsQuery query, CancellationToken cancellationToken)
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var tokens = await refreshTokenStore.ListActiveByUserAsync(user.Value!.Id, timeProvider.GetUtcNow(), cancellationToken);
        IReadOnlyList<OAuthGrantResponse> grants = tokens
            .GroupBy(t => t.FamilyId)
            .Select(group =>
            {
                var latest = group.OrderByDescending(t => t.CreatedAtUtc).First();
                var earliest = group.OrderBy(t => t.CreatedAtUtc).First();
                return new OAuthGrantResponse(
                    latest.FamilyId,
                    latest.ClientId,
                    latest.ClientName,
                    OAuthScopeCatalog.Split(latest.Scope),
                    earliest.CreatedAtUtc,
                    latest.ExpiresAtUtc
                );
            })
            .OrderByDescending(g => g.CreatedAtUtc)
            .ToArray();

        return Result.Success(grants);
    }
}

public sealed class RevokeOAuthGrantCommandHandler(
    ICurrentUserService currentUser,
    IOAuthRefreshTokenStore refreshTokenStore,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RevokeOAuthGrantCommand, Result>
{
    public async Task<Result> Handle(RevokeOAuthGrantCommand command, CancellationToken cancellationToken)
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await refreshTokenStore.AcquireFamilyLockAsync(command.FamilyId, cancellationToken);

        var affected = await refreshTokenStore.RevokeFamilyForUserAsync(
            command.FamilyId,
            user.Value!.Id,
            timeProvider.GetUtcNow(),
            cancellationToken
        );

        await transaction.CommitAsync(cancellationToken);

        return affected > 0 ? Result.Success() : OAuthErrors.GrantNotFound;
    }
}
