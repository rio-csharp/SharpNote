using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeNotebookRepository : INotebookRepository, INotebookReadStore
{
    private readonly List<Notebook> _pending = [];
    private readonly Dictionary<Guid, (string UserName, string DisplayName)> _owners = [];

    public List<Notebook> Notebooks { get; } = [];

    public void Add(Notebook notebook) => _pending.Add(notebook);

    public void Remove(Notebook notebook)
    {
        Notebooks.Remove(notebook);
        _pending.Remove(notebook);
    }

    public void Seed(params Notebook[] notebooks) => Notebooks.AddRange(notebooks);

    public void OwnedBy(Guid ownerId, string userName, string? displayName = null) =>
        _owners[ownerId] = (userName, displayName ?? userName);

    public Func<Guid, Guid, bool> IsSharedWith { get; set; } = (_, _) => false;

    public void Commit()
    {
        Notebooks.AddRange(_pending);
        _pending.Clear();
    }

    public Task<Notebook?> FindByIdAsync(Guid notebookId, CancellationToken cancellationToken) =>
        Task.FromResult(Notebooks.FirstOrDefault(candidate => candidate.Id == notebookId));

    public Task<NotebookAccess?> FindAccessibleAsync(
        Guid userId,
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    )
    {
        var notebook = Notebooks.FirstOrDefault(candidate => candidate.Id == notebookId);
        if (notebook is null)
        {
            return Task.FromResult<NotebookAccess?>(null);
        }

        if (notebook.OwnerId == userId)
        {
            var owner = OwnerOf(notebook.OwnerId);
            return Task.FromResult<NotebookAccess?>(
                new NotebookAccess(notebook, owner.UserName, owner.DisplayName, IsSharedRecipient: false)
            );
        }

        if (IsSharedWith(notebookId, userId))
        {
            var owner = OwnerOf(notebook.OwnerId);
            return Task.FromResult<NotebookAccess?>(
                new NotebookAccess(notebook, owner.UserName, owner.DisplayName, IsSharedRecipient: true)
            );
        }

        return Task.FromResult<NotebookAccess?>(null);
    }

    public Task<Notebook?> FindForUpdateAsync(Guid notebookId, CancellationToken cancellationToken) =>
        Task.FromResult(Notebooks.FirstOrDefault(notebook => notebook.Id == notebookId));

    public Task<Notebook?> FindBySlugAsync(Guid ownerId, string slug, CancellationToken cancellationToken) =>
        Task.FromResult(Notebooks.FirstOrDefault(notebook => notebook.OwnerId == ownerId && notebook.Slug == slug));

    public Task<Notebook?> FindByTitleAsync(Guid ownerId, string title, CancellationToken cancellationToken) =>
        Task.FromResult(
            Notebooks.FirstOrDefault(notebook =>
                notebook.OwnerId == ownerId && string.Equals(notebook.Title, title.Trim(), StringComparison.OrdinalIgnoreCase)
            )
        );

    public Task<bool> SlugExistsAsync(Guid ownerId, string slug, CancellationToken cancellationToken) =>
        Task.FromResult(Notebooks.Any(notebook => notebook.OwnerId == ownerId && notebook.Slug == slug));

    public Task<IReadOnlyList<NotebookSummaryData>> ListOwnedAsync(
        Guid ownerId,
        NotebookListScope scope,
        string? search,
        int skip,
        int take,
        CancellationToken cancellationToken
    )
    {
        var ordered =
            scope == NotebookListScope.Trash
                ? Owned(ownerId, scope, search).OrderByDescending(n => n.TrashedAtUtc).ThenByDescending(n => n.Id)
                : Owned(ownerId, scope, search)
                    .OrderByDescending(n => n.IsPinned)
                    .ThenByDescending(n => n.UpdatedAtUtc)
                    .ThenByDescending(n => n.Id);

        return Task.FromResult<IReadOnlyList<NotebookSummaryData>>(ordered.Skip(skip).Take(take).Select(n => ToSummary(n, scope)).ToList());
    }

    public Task<int> CountOwnedAsync(Guid ownerId, NotebookListScope scope, string? search, CancellationToken cancellationToken) =>
        Task.FromResult(Owned(ownerId, scope, search).Count());

    public Task<IReadOnlyList<NotebookSummaryData>> ListPublicAsync(
        string? search,
        int skip,
        int take,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<IReadOnlyList<NotebookSummaryData>>(
            PubliclyReadable(search)
                .OrderByDescending(n => n.UpdatedAtUtc)
                .ThenByDescending(n => n.Id)
                .Skip(skip)
                .Take(take)
                .Select(n => ToSummary(n, null))
                .ToList()
        );

    public Task<int> CountPublicAsync(string? search, CancellationToken cancellationToken) =>
        Task.FromResult(PubliclyReadable(search).Count());

    private IEnumerable<Notebook> Owned(Guid ownerId, NotebookListScope scope, string? search) =>
        (
            scope == NotebookListScope.Trash
                ? Notebooks.Where(notebook => notebook.OwnerId == ownerId && notebook.IsTrashed)
                : Notebooks.Where(notebook => notebook.OwnerId == ownerId && !notebook.IsTrashed)
        ).Where(notebook => MatchesSearch(notebook, search));

    private IEnumerable<Notebook> PubliclyReadable(string? search) =>
        Notebooks.Where(notebook => notebook.IsPubliclyReadable && MatchesSearch(notebook, search));

    private static bool MatchesSearch(Notebook notebook, string? search) =>
        string.IsNullOrWhiteSpace(search)
        || notebook.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (notebook.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false);

    private NotebookSummaryData ToSummary(Notebook notebook, NotebookListScope? scope)
    {
        var owner = OwnerOf(notebook.OwnerId);
        return new(
            notebook.Id,
            owner.UserName,
            owner.DisplayName,
            notebook.Slug,
            notebook.Title,
            notebook.Description,
            notebook.Icon,
            notebook.Visibility,
            notebook.UpdatedAtUtc,
            scope == NotebookListScope.Active ? notebook.IsPinned : null,
            scope == NotebookListScope.Trash ? notebook.TrashedAtUtc : null
        );
    }

    private (string UserName, string DisplayName) OwnerOf(Guid ownerId) =>
        _owners.TryGetValue(ownerId, out var owner) ? owner : ("owner", "owner");
}
