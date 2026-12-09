using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Shared;

public sealed record PageWriteGrant(NotebookGrant NotebookGrant, Page Page);

public static class PageAccessResolver
{
    public static async Task<Result<Notebook>> RequireReadNotebookAsync(
        ICurrentUserAccessor currentUser,
        IUserRepository users,
        INotebookRepository notebooks,
        INotebookShareRepository shares,
        INotebookAccessRepository access,
        IAccessSecretService secrets,
        Guid notebookId,
        string? code,
        CancellationToken cancellationToken
    )
    {
        User? authenticatedUser = null;
        if (currentUser.UserId is not null)
        {
            var actor = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
            if (!actor.IsSuccess)
            {
                return Result.Failure<Notebook>(actor.Error!);
            }

            authenticatedUser = actor.Value!;
        }

        var notebook = await notebooks.FindByIdAsync(notebookId, cancellationToken);
        if (notebook is null || notebook.IsTrashed)
        {
            return Result.Failure<Notebook>(NotebookErrors.NotFound);
        }

        return await CanReadNotebookAsync(authenticatedUser, notebook, shares, access, secrets, code, cancellationToken)
            ? Result.Success(notebook)
            : Result.Failure<Notebook>(NotebookErrors.NotFound);
    }

    public static async Task<bool> CanReadNotebookAsync(
        User? authenticatedUser,
        Notebook notebook,
        INotebookShareRepository shares,
        INotebookAccessRepository access,
        IAccessSecretService secrets,
        string? code,
        CancellationToken cancellationToken
    )
    {
        if (notebook.IsTrashed)
        {
            return false;
        }

        if (authenticatedUser is not null && authenticatedUser.Id == notebook.OwnerId)
        {
            return true;
        }

        if (authenticatedUser is not null && await shares.IsSharedWithAsync(notebook.Id, authenticatedUser.Id, cancellationToken))
        {
            return true;
        }

        if (notebook.IsPubliclyReadable)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var accessCode = await access.FindAccessCodeAsync(notebook.Id, cancellationToken);
        return accessCode is { Enabled: true }
            && secrets.TryUnprotect(notebook.Id, accessCode.ProtectedCode, out var storedCode)
            && storedCode.Matches(code);
    }

    public static async Task<Result<NotebookGrant>> RequireWriteNotebookAsync(
        ICurrentUserAccessor currentUser,
        IUserRepository users,
        INotebookRepository notebooks,
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    )
    {
        var grant = await NotebookAccessResolver.RequireWriteAsync(
            currentUser,
            users,
            notebooks,
            notebookId,
            cancellationToken,
            lockForUpdate: lockForUpdate
        );
        if (!grant.IsSuccess)
        {
            return grant;
        }

        if (grant.Value!.Notebook.IsTrashed)
        {
            return Result.Failure<NotebookGrant>(NotebookErrors.InTrash);
        }

        return grant;
    }

    public static async Task<Result<Page>> RequireReadPageAsync(
        ICurrentUserAccessor currentUser,
        IUserRepository users,
        INotebookRepository notebooks,
        INotebookShareRepository shares,
        INotebookAccessRepository access,
        IAccessSecretService secrets,
        IPageRepository pages,
        Guid pageId,
        string? code,
        CancellationToken cancellationToken
    )
    {
        User? authenticatedUser = null;
        if (currentUser.UserId is not null)
        {
            var actor = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
            if (!actor.IsSuccess)
            {
                return Result.Failure<Page>(actor.Error!);
            }

            authenticatedUser = actor.Value!;
        }

        var page = await pages.FindByIdAsync(pageId, cancellationToken);
        if (page is null || page.IsTrashed)
        {
            return Result.Failure<Page>(PageErrors.NotFound);
        }

        var notebook = await notebooks.FindByIdAsync(page.NotebookId, cancellationToken);
        if (notebook is null || !await CanReadNotebookAsync(authenticatedUser, notebook, shares, access, secrets, code, cancellationToken))
        {
            return Result.Failure<Page>(PageErrors.NotFound);
        }

        return Result.Success(page);
    }

    public static async Task<Result<PageWriteGrant>> RequireWritePageAsync(
        ICurrentUserAccessor currentUser,
        IUserRepository users,
        INotebookRepository notebooks,
        IPageRepository pages,
        Guid pageId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    )
    {
        var actor = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
        if (!actor.IsSuccess)
        {
            return Result.Failure<PageWriteGrant>(actor.Error!);
        }

        var notebookId = await pages.FindNotebookIdAsync(pageId, cancellationToken);
        if (notebookId is null)
        {
            return Result.Failure<PageWriteGrant>(PageErrors.NotFound);
        }

        var access = await notebooks.FindAccessibleAsync(
            actor.Value!.Id,
            notebookId.Value,
            cancellationToken,
            lockForUpdate: lockForUpdate
        );
        if (access is null || !access.Role.Grants(NotebookRole.Write))
        {
            return Result.Failure<PageWriteGrant>(PageErrors.NotFound);
        }

        if (access.Notebook.IsTrashed)
        {
            return Result.Failure<PageWriteGrant>(NotebookErrors.InTrash);
        }

        var page = await pages.FindByIdAsync(pageId, cancellationToken);
        if (page is null)
        {
            return Result.Failure<PageWriteGrant>(PageErrors.NotFound);
        }

        return Result.Success(
            new PageWriteGrant(
                new NotebookGrant(actor.Value, access.Notebook, access.OwnerUserName, access.OwnerDisplayName, access.Role),
                page
            )
        );
    }
}
