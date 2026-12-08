using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeNotebookShareRepository : INotebookShareRepository
{
    private readonly List<NotebookShare> _pending = [];
    private readonly List<SharedNotebook> _incoming = [];

    public List<NotebookShare> Shares { get; } = [];

    public void Seed(NotebookShare share) => Shares.Add(share);

    public void SeedIncoming(Guid recipientId, NotebookSummaryData summary, DateTimeOffset grantedAtUtc) => _incoming.Add(new SharedNotebook(recipientId, summary, grantedAtUtc));

    public void Commit()
    {
        Shares.AddRange(_pending);
        _pending.Clear();
    }

    public Task<bool> IsSharedWithAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken)
        => Task.FromResult(Shares.Any(share => share.NotebookId == notebookId && share.RecipientId == recipientId));

    public Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken)
        => Task.FromResult(Shares.FirstOrDefault(share => share.NotebookId == notebookId && share.RecipientId == recipientId));

    public Task<NotebookShare?> FindByIdentifierAsync(Guid notebookId, string recipientIdentifier, CancellationToken cancellationToken)
        => Task.FromResult(Shares.FirstOrDefault(share => share.NotebookId == notebookId && share.RecipientIdentifier == recipientIdentifier));

    public Task<IReadOnlyList<NotebookShare>> ListPendingAsync(IReadOnlyCollection<string> recipientIdentifiers, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<NotebookShare>>(Shares
            .Where(share => share.RecipientId is null && recipientIdentifiers.Contains(share.RecipientIdentifier))
            .ToList());

    public Task<IReadOnlyList<NotebookShareData>> ListForNotebookAsync(Guid notebookId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<NotebookShareData>>(Shares
            .Where(share => share.NotebookId == notebookId)
            .OrderByDescending(share => share.GrantedAtUtc)
            .ThenBy(share => share.RecipientIdentifier)
            .Select(share => new NotebookShareData(share.NotebookId, share.RecipientIdentifier, share.Role, share.GrantedAtUtc))
            .ToList());

    public Task<IReadOnlyList<NotebookSummaryData>> ListSharedWithAsync(Guid recipientId, string? search, NotebookSort? sort, int skip, int take, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<NotebookSummaryData>>(Incoming(recipientId, search, sort).Skip(skip).Take(take).ToList());

    public Task<int> CountSharedWithAsync(Guid recipientId, string? search, CancellationToken cancellationToken)
        => Task.FromResult(Incoming(recipientId, search, sort: null).Count());

    public void Add(NotebookShare share) => _pending.Add(share);

    public void Remove(NotebookShare share)
    {
        Shares.Remove(share);
        _pending.Remove(share);
    }

    public Task DeleteAllForNotebookAsync(Guid notebookId, CancellationToken cancellationToken)
    {
        Shares.RemoveAll(share => share.NotebookId == notebookId);
        _pending.RemoveAll(share => share.NotebookId == notebookId);
        _incoming.RemoveAll(entry => entry.Summary.Id == notebookId);
        return Task.CompletedTask;
    }

    private IEnumerable<NotebookSummaryData> Incoming(Guid recipientId, string? search, NotebookSort? sort)
    {
        var matching = _incoming
            .Where(entry => entry.RecipientId == recipientId
                && (string.IsNullOrWhiteSpace(search) || entry.Summary.Title.Contains(search, StringComparison.OrdinalIgnoreCase)));

        return sort switch
        {
            NotebookSort.TitleAsc => matching.OrderBy(entry => entry.Summary.Title, StringComparer.Ordinal).ThenBy(entry => entry.Summary.Id).Select(entry => entry.Summary),
            NotebookSort.UpdatedDesc or NotebookSort.CreatedDesc => matching.OrderByDescending(entry => entry.Summary.UpdatedAtUtc).ThenByDescending(entry => entry.Summary.Id).Select(entry => entry.Summary),
            _ => matching.OrderByDescending(entry => entry.GrantedAtUtc).ThenByDescending(entry => entry.Summary.Id).Select(entry => entry.Summary),
        };
    }

    private sealed record SharedNotebook(Guid RecipientId, NotebookSummaryData Summary, DateTimeOffset GrantedAtUtc);
}
