using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookShareReadStore(SharpNoteDbContext dbContext) : INotebookShareReadStore
{
    public Task<bool> ExistsAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.AnyAsync(share => share.NotebookId == notebookId && share.RecipientId == recipientId, cancellationToken);

    public async Task<IReadOnlyList<NotebookShareData>> ListForNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        await (
            from share in dbContext.NotebookShares
            join recipient in dbContext.Users on share.RecipientId equals recipient.Id
            where share.NotebookId == notebookId
            orderby share.GrantedAtUtc descending, recipient.UserName
            select new NotebookShareData(share.NotebookId, recipient.UserName, share.GrantedAtUtc)
        ).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListSharedWithAsync(
        Guid recipientId,
        string? search,
        int skip,
        int take,
        CancellationToken cancellationToken
    )
    {
        var pagedShares = (
            from share in dbContext.NotebookShares
            join notebook in dbContext.Notebooks.WhereMatchesSearch(search) on share.NotebookId equals notebook.Id
            where share.RecipientId == recipientId && notebook.TrashedAtUtc == null
            orderby share.GrantedAtUtc descending, notebook.Id descending
            select new { share.NotebookId, share.GrantedAtUtc }
        )
            .Skip(skip)
            .Take(take);

        var pagedNotebooks =
            from share in pagedShares
            join notebook in dbContext.Notebooks on share.NotebookId equals notebook.Id
            select notebook;

        return await (
            from share in pagedShares
            join item in pagedNotebooks.WithLastActivity(dbContext) on share.NotebookId equals item.Notebook.Id
            join owner in dbContext.Users on item.Notebook.OwnerId equals owner.Id
            orderby share.GrantedAtUtc descending, item.Notebook.Id descending
            select new NotebookSummaryData(
                item.Notebook.Id,
                owner.UserName,
                owner.DisplayName,
                item.Notebook.Slug,
                item.Notebook.Title,
                item.Notebook.Description,
                item.Notebook.Icon,
                item.Notebook.Visibility,
                item.LastActivityAtUtc,
                null,
                null
            )
        ).ToListAsync(cancellationToken);
    }

    public Task<int> CountSharedWithAsync(Guid recipientId, string? search, CancellationToken cancellationToken) =>
        (
            from share in dbContext.NotebookShares
            join notebook in dbContext.Notebooks.WhereMatchesSearch(search) on share.NotebookId equals notebook.Id
            where share.RecipientId == recipientId && notebook.TrashedAtUtc == null
            select share.NotebookId
        ).CountAsync(cancellationToken);
}
