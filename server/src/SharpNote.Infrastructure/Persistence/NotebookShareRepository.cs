using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookShareRepository(SharpNoteDbContext dbContext) : INotebookShareRepository
{
    public Task<bool> IsSharedWithAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.AnyAsync(
            share => share.NotebookId == notebookId && share.RecipientId != null && share.RecipientId == recipientId,
            cancellationToken
        );

    public Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.FirstOrDefaultAsync(
            share => share.NotebookId == notebookId && share.RecipientId != null && share.RecipientId == recipientId,
            cancellationToken
        );

    public Task<NotebookShare?> FindByIdentifierAsync(Guid notebookId, string recipientIdentifier, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.FirstOrDefaultAsync(
            share => share.NotebookId == notebookId && share.RecipientIdentifier == recipientIdentifier,
            cancellationToken
        );

    public Task<NotebookShare?> FindByIdAsync(Guid notebookId, Guid shareId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.FirstOrDefaultAsync(share => share.Id == shareId && share.NotebookId == notebookId, cancellationToken);

    public async Task<IReadOnlyList<NotebookInvitationData>> ListPendingInvitationsAsync(
        Guid recipientId,
        IReadOnlyCollection<string> recipientIdentifiers,
        CancellationToken cancellationToken
    )
    {
        return await (
            from share in dbContext.NotebookShares
            join notebook in dbContext.Notebooks on share.NotebookId equals notebook.Id
            join owner in dbContext.Users on notebook.OwnerId equals owner.Id
            where
                share.RecipientId == null
                && recipientIdentifiers.Contains(share.RecipientIdentifier)
                && notebook.TrashedAtUtc == null
                && notebook.OwnerId != recipientId
            orderby share.GrantedAtUtc descending, share.Id descending
            select new NotebookInvitationData(share.Id, notebook.Id, notebook.Title, owner.UserName, owner.DisplayName, share.Role)
        ).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<NotebookShareData>> ListForNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        await dbContext
            .NotebookShares.Where(share => share.NotebookId == notebookId)
            .OrderByDescending(share => share.GrantedAtUtc)
            .ThenBy(share => share.RecipientIdentifier)
            .Select(share => new NotebookShareData(
                share.NotebookId,
                share.RecipientIdentifier,
                share.Role,
                share.GrantedAtUtc,
                share.RecipientId == null
            ))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListSharedWithAsync(
        Guid recipientId,
        string? search,
        NotebookSort? sort,
        int skip,
        int take,
        CancellationToken cancellationToken
    ) => await Shared(recipientId, search, sort).Skip(skip).Take(take).ToListAsync(cancellationToken);

    public Task<int> CountSharedWithAsync(Guid recipientId, string? search, CancellationToken cancellationToken) =>
        (
            from share in dbContext.NotebookShares
            join notebook in dbContext.Notebooks.WhereMatchesSearch(search) on share.NotebookId equals notebook.Id
            where share.RecipientId != null && share.RecipientId == recipientId && notebook.TrashedAtUtc == null
            select share.Id
        ).CountAsync(cancellationToken);

    public void Add(NotebookShare share) => dbContext.NotebookShares.Add(share);

    public void Remove(NotebookShare share) => dbContext.NotebookShares.Remove(share);

    public Task DeleteAllForNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.Where(share => share.NotebookId == notebookId).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<NotebookSummaryData> Shared(Guid recipientId, string? search, NotebookSort? sort)
    {
        var joined =
            from share in dbContext.NotebookShares
            join notebook in dbContext.Notebooks.WhereMatchesSearch(search) on share.NotebookId equals notebook.Id
            join owner in dbContext.Users on notebook.OwnerId equals owner.Id
            where share.RecipientId != null && share.RecipientId == recipientId && notebook.TrashedAtUtc == null
            select new
            {
                share,
                notebook,
                owner,
            };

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
            x.notebook.UpdatedAtUtc,
            x.notebook.Description,
            x.share.Role
        ));
    }
}
