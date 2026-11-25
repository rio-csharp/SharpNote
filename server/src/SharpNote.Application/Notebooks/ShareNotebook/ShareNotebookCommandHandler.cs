using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.ShareNotebook;

/// <remarks>
/// Sharing with an account that already has the notebook keeps the original grant time but applies the
/// role the request names, so re-sharing is how a role is raised or lowered. A client that repeats the
/// same request still cannot tell the difference.
/// </remarks>
public sealed class ShareNotebookCommandHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, INotebookShareRepository shares, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : ICommandHandler<ShareNotebookCommand, Result<NotebookShareResponse>>
{
    public async Task<Result<NotebookShareResponse>> Handle(ShareNotebookCommand command, CancellationToken cancellationToken)
    {
        if (!NotebookRoleNames.TryParse(command.Role, out var role))
        {
            return Result.Failure<NotebookShareResponse>(NotebookErrors.InvalidRole);
        }

        var access = await NotebookAccessResolver.RequireManageAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return Result.Failure<NotebookShareResponse>(access.Error!);
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookShareResponse>(NotebookErrors.InTrash);
        }

        var recipient = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(command.UserName), cancellationToken);
        if (recipient is null)
        {
            return Result.Failure<NotebookShareResponse>(NotebookErrors.ShareRecipientNotFound);
        }

        if (recipient.Id == notebook.OwnerId)
        {
            return Result.Failure<NotebookShareResponse>(NotebookErrors.ShareOwner);
        }

        var existing = await shares.FindAsync(notebook.Id, recipient.Id, cancellationToken);
        if (existing is not null)
        {
            return await ApplyRoleAsync(existing, role, recipient.UserName, recipient.DisplayName, cancellationToken);
        }

        var share = NotebookShare.Create(notebook.Id, recipient.Id, role, timeProvider.GetUtcNow());
        shares.Add(share);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Another request inserted the same grant between the lookup and the commit, so the first grant wins.
            // A racing grant that was revoked again reads as null, and a vanished share is a successful retry.
            return await shares.FindAsync(notebook.Id, recipient.Id, cancellationToken) is { } concurrent
                ? await ApplyRoleAsync(concurrent, role, recipient.UserName, recipient.DisplayName, cancellationToken)
                : Result.Success(new NotebookShareResponse(notebook.Id, recipient.UserName, recipient.DisplayName, NotebookRoleNames.ToName(role), share.GrantedAtUtc));
        }

        return Result.Success(new NotebookShareResponse(notebook.Id, recipient.UserName, recipient.DisplayName, NotebookRoleNames.ToName(share.Role), share.GrantedAtUtc));
    }

    private async Task<Result<NotebookShareResponse>> ApplyRoleAsync(NotebookShare share, NotebookRole role, string recipientUserName, string recipientDisplayName, CancellationToken cancellationToken)
    {
        if (share.Role != role)
        {
            share.ChangeRole(role);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(new NotebookShareResponse(share.NotebookId, recipientUserName, recipientDisplayName, NotebookRoleNames.ToName(share.Role), share.GrantedAtUtc));
    }
}
