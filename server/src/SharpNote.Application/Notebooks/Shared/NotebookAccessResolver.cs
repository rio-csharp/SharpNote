using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Shared;

public sealed record NotebookGrant(User Actor, Notebook Notebook, string OwnerUserName, string OwnerDisplayName, NotebookRole Role);

/// <remarks>
/// Every owner-scoped request passes through here, so each handler states the role it needs and none of
/// them can drift into a looser check. A caller without that role is answered not-found: whether a
/// notebook exists is not something a stranger gets to learn.
/// </remarks>
public static class NotebookAccessResolver
{
    public static Task<Result<NotebookGrant>> RequireReadAsync(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, Guid notebookId, CancellationToken cancellationToken)
        => RequireAsync(currentUser, users, notebooks, notebookId, NotebookRole.Read, cancellationToken);

    public static Task<Result<NotebookGrant>> RequireWriteAsync(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, Guid notebookId, CancellationToken cancellationToken)
        => RequireAsync(currentUser, users, notebooks, notebookId, NotebookRole.Write, cancellationToken);

    /// <remarks>
    /// With <paramref name="lockForUpdate"/> enabled, the caller must start a transaction first and keep it open through the write.
    /// </remarks>
    public static Task<Result<NotebookGrant>> RequireManageAsync(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, Guid notebookId, CancellationToken cancellationToken, bool lockForUpdate = false)
        => RequireAsync(currentUser, users, notebooks, notebookId, NotebookRole.Manage, cancellationToken, lockForUpdate: lockForUpdate);

    private static async Task<Result<NotebookGrant>> RequireAsync(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, Guid notebookId, NotebookRole requiredRole, CancellationToken cancellationToken, bool lockForUpdate = false)
    {
        var actor = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
        if (!actor.IsSuccess)
        {
            return Result.Failure<NotebookGrant>(actor.Error!);
        }

        var access = await notebooks.FindAccessibleAsync(actor.Value!.Id, notebookId, cancellationToken, lockForUpdate: lockForUpdate);
        if (access is null || !access.Role.Grants(requiredRole))
        {
            return Result.Failure<NotebookGrant>(NotebookErrors.NotFound);
        }

        return Result.Success(new NotebookGrant(actor.Value, access.Notebook, access.OwnerUserName, access.OwnerDisplayName, access.Role));
    }
}
