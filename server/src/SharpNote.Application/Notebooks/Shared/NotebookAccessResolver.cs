using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Shared;

public sealed record NotebookGrant(User Actor, Notebook Notebook, string OwnerUserName, string OwnerDisplayName, bool IsOwner);

internal sealed class NotebookAccessResolver(ICurrentUserService currentUser, INotebookRepository notebooks) : INotebookAccessResolver
{
    public Task<Result<NotebookGrant>> RequireReadAsync(Guid notebookId, CancellationToken cancellationToken) =>
        RequireAsync(notebookId, ownerOnly: false, lockForUpdate: false, cancellationToken);

    public Task<Result<NotebookGrant>> RequireOwnerAsync(
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    ) => RequireAsync(notebookId, ownerOnly: true, lockForUpdate: lockForUpdate, cancellationToken);

    private async Task<Result<NotebookGrant>> RequireAsync(
        Guid notebookId,
        bool ownerOnly,
        bool lockForUpdate,
        CancellationToken cancellationToken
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
        if (ownerOnly && !isOwner)
        {
            return NotebookErrors.NotFound;
        }

        if (!isOwner && !access.IsSharedRecipient)
        {
            return NotebookErrors.NotFound;
        }

        return Result.Success(new NotebookGrant(actor.Value, access.Notebook, access.OwnerUserName, access.OwnerDisplayName, isOwner));
    }
}
