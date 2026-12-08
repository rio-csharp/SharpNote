using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.ShareNotebook;

/// <remarks>
/// The recipient is a user name or an email address, and sharing with one that no account has yet still
/// succeeds: the grant waits, and the account that registers with that identifier receives it. The answer
/// never depends on whether an account exists, so the endpoint cannot be used to learn who is registered.
/// Sharing again with the same recipient keeps the original grant time but applies the role the request
/// names, so re-sharing is how a role is raised or lowered.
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

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var access = await NotebookAccessResolver.RequireManageAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return Result.Failure<NotebookShareResponse>(access.Error!);
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookShareResponse>(NotebookErrors.InTrash);
        }

        var identifier = AuthInput.NormalizeIdentifier(command.Recipient);
        var recipient = await RecipientAccounts.FindAsync(users, identifier, cancellationToken);
        if (recipient is not null && recipient.Id == notebook.OwnerId)
        {
            return Result.Failure<NotebookShareResponse>(NotebookErrors.ShareOwner);
        }

        var existing = await FindExistingAsync(notebook.Id, identifier, recipient?.Id, cancellationToken);
        var result = existing is null
            ? await CreateShareAsync(notebook.Id, identifier, recipient?.Id, role, cancellationToken)
            : await ApplyRoleAsync(existing, identifier, role, cancellationToken);

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    private async Task<Result<NotebookShareResponse>> CreateShareAsync(Guid notebookId, string identifier, Guid? recipientId, NotebookRole role, CancellationToken cancellationToken)
    {
        var share = NotebookShare.Create(notebookId, identifier, recipientId, role, timeProvider.GetUtcNow());
        shares.Add(share);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            unitOfWork.DiscardChanges();

            // Another request inserted the same grant between the lookup and the commit, so the first grant wins.
            return await FindExistingAsync(notebookId, identifier, recipientId, cancellationToken) is { } concurrent
                ? await ApplyRoleAsync(concurrent, identifier, role, cancellationToken)
                : Result.Failure<NotebookShareResponse>(CommonErrors.ConcurrencyConflict);
        }

        return Result.Success(Respond(share, identifier));
    }

    private async Task<NotebookShare?> FindExistingAsync(Guid notebookId, string identifier, Guid? recipientId, CancellationToken cancellationToken)
        => await shares.FindByIdentifierAsync(notebookId, identifier, cancellationToken)
            ?? (recipientId is { } id ? await shares.FindAsync(notebookId, id, cancellationToken) : null);

    private async Task<Result<NotebookShareResponse>> ApplyRoleAsync(NotebookShare share, string identifier, NotebookRole role, CancellationToken cancellationToken)
    {
        if (share.Role != role)
        {
            share.ChangeRole(role);

            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyConflictException)
            {
                return Result.Failure<NotebookShareResponse>(CommonErrors.ConcurrencyConflict);
            }
        }

        return Result.Success(Respond(share, identifier));
    }

    private static NotebookShareResponse Respond(NotebookShare share, string identifier)
        => new(share.NotebookId, identifier, NotebookRoleNames.ToName(share.Role), share.GrantedAtUtc);
}
