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
    ) =>
        await (
            from share in dbContext.NotebookShares
            join notebook in dbContext.Notebooks.WhereMatchesSearch(search) on share.NotebookId equals notebook.Id
            join owner in dbContext.Users on notebook.OwnerId equals owner.Id
            where share.RecipientId == recipientId && notebook.TrashedAtUtc == null
            let latestPageAtUtc = dbContext
                .Pages.Where(page => page.NotebookId == notebook.Id && page.TrashedAtUtc == null)
                .Max(page => (DateTimeOffset?)page.UpdatedAtUtc)
            let lastActivityAtUtc = latestPageAtUtc != null && latestPageAtUtc.Value > notebook.UpdatedAtUtc
                ? latestPageAtUtc.Value
                : notebook.UpdatedAtUtc
            orderby share.GrantedAtUtc descending, notebook.Id descending
            select new NotebookSummaryData(
                notebook.Id,
                owner.UserName,
                owner.DisplayName,
                notebook.Slug,
                notebook.Title,
                notebook.Description,
                notebook.Icon,
                notebook.Visibility,
                lastActivityAtUtc,
                null,
                null
            )
        )
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> CountSharedWithAsync(Guid recipientId, string? search, CancellationToken cancellationToken) =>
        (
            from share in dbContext.NotebookShares
            join notebook in dbContext.Notebooks.WhereMatchesSearch(search) on share.NotebookId equals notebook.Id
            where share.RecipientId == recipientId && notebook.TrashedAtUtc == null
            select share.NotebookId
        ).CountAsync(cancellationToken);
}
