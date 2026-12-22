using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeNotebookShareRepository : INotebookShareRepository, INotebookShareReadStore
{
    private readonly List<NotebookShare> _pending = [];
    private readonly List<SharedNotebook> _incoming = [];

    public List<NotebookShare> Shares { get; } = [];

    public Func<Guid, string> UserNameOf { get; set; } = id => id.ToString("N");

    public void Seed(NotebookShare share) => Shares.Add(share);

    public void SeedIncoming(Guid recipientId, NotebookSummaryData summary, DateTimeOffset grantedAtUtc) =>
        _incoming.Add(new SharedNotebook(recipientId, summary, grantedAtUtc));

    public void Commit()
    {
        Shares.AddRange(_pending);
        _pending.Clear();
    }

    public int ExistsCallCount { get; private set; }

    public Task<bool> ExistsAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken)
    {
        ExistsCallCount++;
        return Task.FromResult(Shares.Any(share => share.NotebookId == notebookId && share.RecipientId == recipientId));
    }

    public Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken) =>
        Task.FromResult(Shares.FirstOrDefault(share => share.NotebookId == notebookId && share.RecipientId == recipientId));

    public Task<IReadOnlyList<NotebookShareData>> ListForNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<NotebookShareData>>(
            Shares
                .Where(share => share.NotebookId == notebookId)
                .Select(share => new NotebookShareData(share.NotebookId, UserNameOf(share.RecipientId), share.GrantedAtUtc))
                .OrderByDescending(data => data.GrantedAtUtc)
                .ThenBy(data => data.Recipient, StringComparer.Ordinal)
                .ToList()
        );

    public Task<IReadOnlyList<NotebookSummaryData>> ListSharedWithAsync(
        Guid recipientId,
        string? search,
        int skip,
        int take,
        CancellationToken cancellationToken
    ) => Task.FromResult<IReadOnlyList<NotebookSummaryData>>(Incoming(recipientId, search).Skip(skip).Take(take).ToList());

    public Task<int> CountSharedWithAsync(Guid recipientId, string? search, CancellationToken cancellationToken) =>
        Task.FromResult(Incoming(recipientId, search).Count());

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

    private IEnumerable<NotebookSummaryData> Incoming(Guid recipientId, string? search) =>
        _incoming
            .Where(entry =>
                entry.RecipientId == recipientId
                && (
                    string.IsNullOrWhiteSpace(search)
                    || entry.Summary.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || (entry.Summary.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                )
            )
            .OrderByDescending(entry => entry.GrantedAtUtc)
            .ThenByDescending(entry => entry.Summary.Id)
            .Select(entry => entry.Summary);

    private sealed record SharedNotebook(Guid RecipientId, NotebookSummaryData Summary, DateTimeOffset GrantedAtUtc);
}
