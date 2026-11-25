using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookShareRepository(SharpNoteDbContext dbContext) : INotebookShareRepository
{
    public Task<bool> IsSharedWithAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken)
        => dbContext.NotebookShares.AnyAsync(
            share => share.NotebookId == notebookId && share.RecipientId == recipientId,
            cancellationToken);

    public Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken)
        => dbContext.NotebookShares.FirstOrDefaultAsync(
            share => share.NotebookId == notebookId && share.RecipientId == recipientId,
            cancellationToken);

    public async Task<IReadOnlyList<NotebookShareData>> ListForNotebookAsync(Guid notebookId, CancellationToken cancellationToken)
        => await (from share in dbContext.NotebookShares
                  join recipient in dbContext.Users on share.RecipientId equals recipient.Id
                  where share.NotebookId == notebookId
                  orderby share.GrantedAtUtc descending, recipient.UserName
                  select new NotebookShareData(share.NotebookId, recipient.UserName, recipient.DisplayName, share.Role, share.GrantedAtUtc))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListSharedWithAsync(Guid recipientId, int skip, int take, CancellationToken cancellationToken)
        => await Shared(recipientId).Skip(skip).Take(take).ToListAsync(cancellationToken);

    public Task<int> CountSharedWithAsync(Guid recipientId, CancellationToken cancellationToken)
        => Shared(recipientId).CountAsync(cancellationToken);

    public void Add(NotebookShare share) => dbContext.NotebookShares.Add(share);

    public void Remove(NotebookShare share) => dbContext.NotebookShares.Remove(share);

    private IQueryable<NotebookSummaryData> Shared(Guid recipientId)
        => from share in dbContext.NotebookShares
           join notebook in dbContext.Notebooks on share.NotebookId equals notebook.Id
           join owner in dbContext.Users on notebook.OwnerId equals owner.Id
           where share.RecipientId == recipientId && notebook.TrashedAtUtc == null
           orderby share.GrantedAtUtc descending, notebook.Id descending
           select new NotebookSummaryData(
               notebook.Id,
               owner.UserName,
               owner.DisplayName,
               notebook.Slug,
               notebook.Title,
               notebook.Visibility,
               notebook.UpdatedAtUtc);
}
