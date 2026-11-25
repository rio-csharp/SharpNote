using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks;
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

    public async Task<IReadOnlyList<NotebookSummaryData>> ListSharedWithAsync(Guid recipientId, string? search, NotebookSort? sort, int skip, int take, CancellationToken cancellationToken)
        => await Shared(recipientId, search, sort).Skip(skip).Take(take).ToListAsync(cancellationToken);

    public Task<int> CountSharedWithAsync(Guid recipientId, string? search, CancellationToken cancellationToken)
        => Shared(recipientId, search, sort: null).CountAsync(cancellationToken);

    public void Add(NotebookShare share) => dbContext.NotebookShares.Add(share);

    public void Remove(NotebookShare share) => dbContext.NotebookShares.Remove(share);

    private IQueryable<NotebookSummaryData> Shared(Guid recipientId, string? search, NotebookSort? sort)
    {
        var joined = from share in dbContext.NotebookShares
                     join notebook in dbContext.Notebooks.WhereMatchesSearch(search) on share.NotebookId equals notebook.Id
                     join owner in dbContext.Users on notebook.OwnerId equals owner.Id
                     where share.RecipientId == recipientId && notebook.TrashedAtUtc == null
                     select new { share, notebook, owner };

        var ordered = sort switch
        {
            NotebookSort.CreatedDesc => joined.OrderByDescending(x => x.notebook.CreatedAtUtc).ThenByDescending(x => x.notebook.Id),
            NotebookSort.TitleAsc => joined.OrderBy(x => x.notebook.Title).ThenBy(x => x.notebook.Id),
            NotebookSort.UpdatedDesc => joined.OrderByDescending(x => x.notebook.UpdatedAtUtc).ThenByDescending(x => x.notebook.Id),
            _ => joined.OrderByDescending(x => x.share.GrantedAtUtc).ThenByDescending(x => x.notebook.Id),
        };

        return ordered.Select(x => new NotebookSummaryData(
            x.notebook.Id,
            x.owner.UserName,
            x.owner.DisplayName,
            x.notebook.Slug,
            x.notebook.Title,
            x.notebook.Visibility,
            x.notebook.UpdatedAtUtc));
    }
}
