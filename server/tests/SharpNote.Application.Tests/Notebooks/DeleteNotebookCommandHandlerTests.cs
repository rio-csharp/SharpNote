using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.DeleteNotebook;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Tests.Notebooks;

public class DeleteNotebookCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();
    private readonly FakeMediaAssetRepository _mediaAssets = new();

    [Fact]
    public async Task A_trashed_notebook_is_deleted_permanently()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);
        var asset = MediaAsset.Create(
            _scenario.Owner.Id,
            MediaKind.Image,
            "media/nb-asset.png",
            "nb-asset.png",
            "image/png",
            128,
            "sha",
            DateTimeOffset.UnixEpoch,
            notebook.Id
        );
        _mediaAssets.Add(asset);

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.Empty(_scenario.Notebooks.Notebooks);
        Assert.Empty(_mediaAssets.Assets);
        Assert.Contains(asset.StorageKey, _mediaAssets.PendingDeletions);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
        Assert.True(Assert.Single(_scenario.UnitOfWork.Transactions).Committed);
    }

    [Fact]
    public async Task An_active_notebook_cannot_be_deleted_permanently()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotInTrash, result.Error);
        Assert.Single(_scenario.Notebooks.Notebooks);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Deleting_a_trashed_notebook_frees_its_slug()
    {
        var notebook = _scenario.AddNotebook("notes");
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);
        await Handle(notebook.Id);

        Assert.False(await _scenario.Notebooks.SlugExistsAsync(_scenario.Owner.Id, "notes", CancellationToken.None));
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook(ownerId: other.Id);
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
        Assert.Single(_scenario.Notebooks.Notebooks);
    }

    [Fact]
    public async Task A_concurrency_conflict_is_reported_as_conflict_instead_of_success()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Handle(notebook.Id);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.False(Assert.Single(_scenario.UnitOfWork.Transactions).Committed);
    }

    private Task<Result> Handle(Guid notebookId) =>
        new DeleteNotebookCommandHandler(
            _scenario.AccessResolver,
            _scenario.Notebooks,
            _mediaAssets,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new DeleteNotebookCommand(notebookId), CancellationToken.None);

    private sealed class FakeMediaAssetRepository : IMediaAssetRepository
    {
        public List<MediaAsset> Assets { get; } = [];

        public List<string> PendingDeletions { get; } = [];

        public Task<MediaAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Assets.SingleOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<MediaAsset>> ListByNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaAsset>>(Assets.Where(x => x.NotebookId == notebookId).ToList());

        public Task<long> GetUserStorageBytesAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
            Task.FromResult(Assets.Where(x => x.OwnerUserId == ownerUserId).Sum(x => x.SizeBytes));

        public Task<long> GetTotalStorageBytesAsync(CancellationToken cancellationToken) => Task.FromResult(Assets.Sum(x => x.SizeBytes));

        public Task<long> GetStorageBytesSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
            Task.FromResult(Assets.Where(x => x.CreatedAtUtc >= sinceUtc).Sum(x => x.SizeBytes));

        public Task AcquireInstanceQuotaLockAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Add(MediaAsset asset) => Assets.Add(asset);

        public void Remove(MediaAsset asset) => Assets.Remove(asset);

        public void RemoveRange(IEnumerable<MediaAsset> assets)
        {
            foreach (var asset in assets.ToList())
            {
                Assets.Remove(asset);
            }
        }

        public void EnqueueStorageDeletions(IEnumerable<string> storageKeys, DateTimeOffset nowUtc) =>
            PendingDeletions.AddRange(storageKeys);
    }
}
