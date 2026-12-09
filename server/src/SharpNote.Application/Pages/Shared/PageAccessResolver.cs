using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Shared;

public sealed record PageWriteGrant(NotebookGrant NotebookGrant, Page Page);

internal sealed class PageAccessResolver(
    ICurrentUserService currentUser,
    INotebookRepository notebooks,
    INotebookReadStore notebookReadStore,
    INotebookAccessResolver notebookAccess,
    INotebookReadAccessEvaluator readAccessEvaluator,
    IPageRepository pages,
    IPageReadStore pageReadStore
) : IPageAccessResolver
{
    public async Task<Result<Notebook>> RequireReadNotebookAsync(Guid notebookId, string? code, CancellationToken cancellationToken)
    {
        var user = await currentUser.ResolveOptionalAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var notebook = await notebookReadStore.FindByIdAsync(notebookId, cancellationToken);
        if (notebook is null || notebook.IsTrashed)
        {
            return NotebookErrors.NotFound;
        }

        return await readAccessEvaluator.EvaluateAsync(user.Value, notebook, code, cancellationToken) is not null
            ? Result.Success(notebook)
            : NotebookErrors.NotFound;
    }

    public async Task<Result<NotebookGrant>> RequireWriteNotebookAsync(
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    )
    {
        var grant = await notebookAccess.RequireWriteAsync(notebookId, cancellationToken, lockForUpdate: lockForUpdate);
        if (!grant.IsSuccess)
        {
            return grant;
        }

        if (grant.Value!.Notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
        }

        return grant;
    }

    public async Task<Result<Page>> RequireReadPageAsync(Guid pageId, string? code, CancellationToken cancellationToken)
    {
        var user = await currentUser.ResolveOptionalAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var page = await pageReadStore.FindByIdAsync(pageId, cancellationToken);
        if (page is null || page.IsTrashed)
        {
            return PageErrors.NotFound;
        }

        var notebook = await notebookReadStore.FindByIdAsync(page.NotebookId, cancellationToken);
        if (notebook is null || await readAccessEvaluator.EvaluateAsync(user.Value, notebook, code, cancellationToken) is null)
        {
            return PageErrors.NotFound;
        }

        return Result.Success(page);
    }

    public async Task<Result<PageWriteGrant>> RequireWritePageAsync(
        Guid pageId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    )
    {
        var actor = await currentUser.RequireAsync(cancellationToken);
        if (!actor.IsSuccess)
        {
            return actor.Error;
        }

        var notebookId = await pages.FindNotebookIdAsync(pageId, cancellationToken);
        if (notebookId is null)
        {
            return PageErrors.NotFound;
        }

        var access = await notebooks.FindAccessibleAsync(
            actor.Value!.Id,
            notebookId.Value,
            cancellationToken,
            lockForUpdate: lockForUpdate
        );
        if (access is null || !access.Role.Grants(NotebookRole.Write))
        {
            return PageErrors.NotFound;
        }

        if (access.Notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
        }

        var page = await pages.FindTrackedByIdAsync(pageId, cancellationToken);
        if (page is null)
        {
            return PageErrors.NotFound;
        }

        return Result.Success(
            new PageWriteGrant(
                new NotebookGrant(actor.Value, access.Notebook, access.OwnerUserName, access.OwnerDisplayName, access.Role),
                page
            )
        );
    }
}
