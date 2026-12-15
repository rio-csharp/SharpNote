using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Shared;

public sealed record NotebookGrant(User Actor, Notebook Notebook, string OwnerUserName, string OwnerDisplayName, NotebookRole Role);

internal sealed class NotebookAccessResolver(ICurrentUserService currentUser, INotebookRepository notebooks) : INotebookAccessResolver
{
    public Task<Result<NotebookGrant>> RequireReadAsync(Guid notebookId, CancellationToken cancellationToken) =>
        RequireAsync(notebookId, NotebookRole.Read, cancellationToken);

    public Task<Result<NotebookGrant>> RequireWriteAsync(
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    ) => RequireAsync(notebookId, NotebookRole.Write, cancellationToken, lockForUpdate: lockForUpdate);

    public Task<Result<NotebookGrant>> RequireManageAsync(
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    ) => RequireAsync(notebookId, NotebookRole.Manage, cancellationToken, lockForUpdate: lockForUpdate);

    public Task<Result<NotebookGrant>> RequireOwnerAsync(
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    ) => RequireAsync(notebookId, NotebookRole.Manage, cancellationToken, lockForUpdate: lockForUpdate, ownerOnly: true);

    private async Task<Result<NotebookGrant>> RequireAsync(
        Guid notebookId,
        NotebookRole requiredRole,
        CancellationToken cancellationToken,
        bool lockForUpdate = false,
        bool ownerOnly = false
    )
    {
        var actor = await currentUser.RequireAsync(cancellationToken);
        if (!actor.IsSuccess)
        {
            return actor.Error;
        }

        var access = await notebooks.FindAccessibleAsync(actor.Value!.Id, notebookId, cancellationToken, lockForUpdate: lockForUpdate);
        if (access is null)
        {
            return NotebookErrors.NotFound;
        }

        var isOwner = access.Notebook.OwnerId == actor.Value.Id;
        var effectiveRole = isOwner ? NotebookRole.Manage : access.ShareRole;
        if (effectiveRole is null || !effectiveRole.Value.Grants(requiredRole) || (ownerOnly && !isOwner))
        {
            return NotebookErrors.NotFound;
        }

        return Result.Success(
            new NotebookGrant(actor.Value, access.Notebook, access.OwnerUserName, access.OwnerDisplayName, effectiveRole.Value)
        );
    }
}
