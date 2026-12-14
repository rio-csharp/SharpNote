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
    DateTimeOffset ExpiresAtUtc,
    bool IsRevoked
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

        var families = await refreshTokenStore.ListFamiliesByUserAsync(user.Value!.Id, timeProvider.GetUtcNow(), cancellationToken);
        IReadOnlyList<OAuthGrantResponse> grants = families
            .Select(f => new OAuthGrantResponse(
                f.FamilyId,
                f.ClientId,
                f.ClientName,
                OAuthScopeCatalog.Split(f.Scope),
                f.CreatedAtUtc,
                f.ExpiresAtUtc,
                f.IsRevoked
            ))
            .ToArray();

        return Result.Success(grants);
    }
}

public sealed record DeleteOAuthGrantHistoryCommand(Guid FamilyId) : ICommand<Result>;

public sealed class DeleteOAuthGrantHistoryCommandHandler(
    ICurrentUserService currentUser,
    IOAuthRefreshTokenStore refreshTokenStore,
    IUnitOfWork unitOfWork
) : ICommandHandler<DeleteOAuthGrantHistoryCommand, Result>
{
    public async Task<Result> Handle(DeleteOAuthGrantHistoryCommand command, CancellationToken cancellationToken)
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await refreshTokenStore.AcquireFamilyLockAsync(command.FamilyId, cancellationToken);
        var affected = await refreshTokenStore.DeleteFamilyForUserAsync(command.FamilyId, user.Value!.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return affected > 0 ? Result.Success() : OAuthErrors.GrantNotFound;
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
