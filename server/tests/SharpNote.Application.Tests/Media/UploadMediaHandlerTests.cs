using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.UploadMedia;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Tests.Media;

public sealed class UploadMediaHandlerTests
{
    [Fact]
    public async Task Upload_image_stores_file_and_returns_url()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var options = new MediaOptions
        {
            RootPath = "/tmp",
            MaxTotalStorageBytes = 1024,
            MaxFileSizeBytes = 512,
        };
        var handler = new UploadMediaHandler(
            new FakeCurrentUserService(user),
            repo,
            storage,
            new FakeUnitOfWork(),
            options,
            TimeProvider.System
        );

        var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
        using var stream = new MemoryStream(bytes);
        var result = await handler.Handle(new UploadMediaCommand("photo.png", "image/png", bytes.Length, stream, MediaKind.Image), default);

        Assert.True(result.IsSuccess);
        Assert.Equal("image", result.Value!.Kind);
        Assert.Equal($"/api/media/{result.Value.Id}", result.Value.Url);
        Assert.Equal("image/png", result.Value.ContentType);
        Assert.Equal(bytes.Length, result.Value.SizeBytes);
        Assert.Single(storage.Files);
    }

    [Fact]
    public async Task Duplicate_upload_deduplicates_physical_file_and_does_not_double_count_quota()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var options = new MediaOptions
        {
            RootPath = "/tmp",
            MaxTotalStorageBytes = 10,
            MaxFileSizeBytes = 10,
        };
        var handler = new UploadMediaHandler(
            new FakeCurrentUserService(user),
            repo,
            storage,
            new FakeUnitOfWork(),
            options,
            TimeProvider.System
        );

        var bytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        using var stream1 = new MemoryStream(bytes);
        var first = await handler.Handle(new UploadMediaCommand("a.mp3", "audio/mpeg", bytes.Length, stream1, MediaKind.Audio), default);
        using var stream2 = new MemoryStream(bytes);
        var second = await handler.Handle(new UploadMediaCommand("b.mp3", "audio/mpeg", bytes.Length, stream2, MediaKind.Audio), default);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.NotEqual(first.Value!.Id, second.Value!.Id);
        Assert.Single(storage.Files);
    }

    [Fact]
    public async Task Upload_rejects_when_total_storage_budget_is_exceeded()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var options = new MediaOptions
        {
            RootPath = "/tmp",
            MaxTotalStorageBytes = 10,
            MaxFileSizeBytes = 10,
        };
        var handler = new UploadMediaHandler(
            new FakeCurrentUserService(user),
            repo,
            storage,
            new FakeUnitOfWork(),
            options,
            TimeProvider.System
        );

        var bytes1 = new byte[] { 1, 2, 3, 4, 5, 6 };
        using var s1 = new MemoryStream(bytes1);
        var first = await handler.Handle(new UploadMediaCommand("a.mp3", "audio/mpeg", bytes1.Length, s1, MediaKind.Audio), default);
        Assert.True(first.IsSuccess);

        var bytes2 = new byte[] { 9, 8, 7, 6, 5, 4 };
        using var s2 = new MemoryStream(bytes2);
        var second = await handler.Handle(new UploadMediaCommand("b.mp3", "audio/mpeg", bytes2.Length, s2, MediaKind.Audio), default);

        Assert.False(second.IsSuccess);
        Assert.Equal("media.storage_quota_exceeded", second.Error!.Code);
    }

    [Fact]
    public void MediaFileRules_supports_srt_and_vtt_subtitles_with_generic_mime()
    {
        Assert.True(
            MediaFileRules.TryResolve(
                "lesson.srt",
                "application/octet-stream",
                MediaKind.Subtitle,
                out var kind,
                out var mime,
                out var ext,
                out _
            )
        );
        Assert.Equal(MediaKind.Subtitle, kind);
        Assert.Equal("application/x-subrip", mime);
        Assert.Equal(".srt", ext);

        Assert.True(MediaFileRules.TryResolve("lesson.vtt", "text/plain", MediaKind.Subtitle, out kind, out mime, out ext, out _));
        Assert.Equal(MediaKind.Subtitle, kind);
        Assert.Equal("text/vtt", mime);
        Assert.Equal(".vtt", ext);
    }

    private sealed class FakeCurrentUserService(User user) : ICurrentUserService
    {
        public Task<Result<User>> RequireAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success(user));

        public Task<Result<User?>> ResolveOptionalAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<User?>(user));
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void DiscardChanges() { }

        public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class InMemoryMediaStorage : IMediaStorage
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public async Task SaveAsync(string storageKey, Stream content, CancellationToken cancellationToken)
        {
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken);
            Files[storageKey] = ms.ToArray();
        }

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(Files.TryGetValue(storageKey, out var bytes) ? new MemoryStream(bytes) : null);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult(Files.ContainsKey(storageKey));

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            Files.Remove(storageKey);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryMediaAssetRepository : IMediaAssetRepository
    {
        private readonly List<MediaAsset> _items = [];

        public Task<MediaAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_items.SingleOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<MediaAsset>> FindByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaAsset>>(_items.Where(x => ids.Contains(x.Id)).ToList());

        public Task<MediaAsset?> FindLocalBySha256Async(string sha256, CancellationToken cancellationToken) =>
            Task.FromResult(_items.FirstOrDefault(x => x.StorageProvider == MediaStorageProvider.Local && x.Sha256 == sha256));

        public Task<long> GetTotalLocalStorageBytesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(
                _items
                    .Where(x => x.StorageProvider == MediaStorageProvider.Local)
                    .GroupBy(x => x.StorageKey)
                    .Sum(g => g.Max(x => x.SizeBytes))
            );

        public Task<int> CountLocalByStorageKeyAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult(_items.Count(x => x.StorageProvider == MediaStorageProvider.Local && x.StorageKey == storageKey));

        public void Add(MediaAsset asset) => _items.Add(asset);

        public void Remove(MediaAsset asset) => _items.Remove(asset);
    }
}
