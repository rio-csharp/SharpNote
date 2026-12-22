using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.UploadMedia;
using SharpNote.Application.Media.UploadTicket;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;
using SharpNote.Domain.Notebooks;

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
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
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
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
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
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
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

        var longName = new string('a', MediaAsset.MaxFileNameLength);
        Assert.True(MediaFileRules.TryResolve(longName, "image/png", MediaKind.Image, out kind, out mime, out ext, out var sanitized));
        Assert.Equal(MediaKind.Image, kind);
        Assert.EndsWith(".png", sanitized);
        Assert.Equal(MediaAsset.MaxFileNameLength, sanitized.Length);
    }

    [Fact]
    public async Task Upload_with_explicit_owner_id_succeeds_for_existing_user_and_rejects_missing_user()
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
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
            repo,
            storage,
            new FakeUnitOfWork(),
            options,
            TimeProvider.System
        );

        var bytes = new byte[] { 1, 2, 3, 4 };
        using var okStream = new MemoryStream(bytes);
        var ok = await handler.Handle(
            new UploadMediaCommand("voice.mp3", "audio/mpeg", bytes.Length, okStream, MediaKind.Audio, null, user.Id),
            default
        );
        Assert.True(ok.IsSuccess);
        Assert.Equal("audio", ok.Value!.Kind);

        using var missingStream = new MemoryStream(bytes);
        var missing = await handler.Handle(
            new UploadMediaCommand("voice.mp3", "audio/mpeg", bytes.Length, missingStream, MediaKind.Audio, null, Guid.CreateVersion7()),
            default
        );
        Assert.False(missing.IsSuccess);
        Assert.Equal("media.invalid_upload_ticket", missing.Error!.Code);
    }

    [Fact]
    public async Task CreateMediaUploadTicketHandler_builds_signed_upload_url_and_allowed_extensions()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var notebook = Notebook.Create(user.Id, "Notes", null, null, "notes", DateTimeOffset.UtcNow);
        var notebooks = new FakeNotebookRepository();
        notebooks.Seed(notebook);
        var notebookId = notebook.Id;
        var options = new MediaOptions
        {
            RootPath = "/tmp",
            MaxTotalStorageBytes = 1024,
            MaxFileSizeBytes = 25 * 1024 * 1024,
        };
        var handler = new CreateMediaUploadTicketHandler(
            new FakeCurrentUserService(user),
            notebooks,
            new FakeTicketService(),
            new FakeOAuthSettings(),
            options
        );

        var result = await handler.Handle(new CreateMediaUploadTicketCommand(MediaKind.Audio, notebookId), default);

        Assert.True(result.IsSuccess);
        Assert.Equal("https://note.example.com/api/media/ticket-upload?ticket=fake-ticket", result.Value!.UploadUrl);
        Assert.Equal("/api/media/ticket-upload?ticket=fake-ticket", result.Value.RelativeUploadUrl);
        Assert.Equal("POST", result.Value.Method);
        Assert.Equal("multipart/form-data", result.Value.ContentType);
        Assert.Equal("file", result.Value.FormField);
        Assert.Equal("audio", result.Value.Kind);
        Assert.Equal(notebookId, result.Value.NotebookId);
        Assert.Contains(".mp3", result.Value.AllowedExtensions);
        Assert.DoesNotContain(".png", result.Value.AllowedExtensions);
        Assert.Contains("curl -X POST", result.Value.CurlExample);
    }

    private sealed class FakeUserRepository(User user) : IUserRepository
    {
        public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> UserNameExistsAsync(string userName, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == user.Id ? user : null);

        public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) => Task.FromResult<User?>(null);

        public Task<User?> FindByUserNameAsync(string userName, CancellationToken cancellationToken) => Task.FromResult<User?>(null);

        public void Add(User item) { }

        public void UpdatePasswordHash(User item) { }
    }

    private sealed class FakeTicketService : IMediaUploadTicketService
    {
        public IssuedMediaUploadTicket CreateTicket(Guid userId, MediaKind? kind, Guid? notebookId, TimeSpan lifetime) =>
            new("fake-ticket", DateTimeOffset.UtcNow.Add(lifetime));

        public bool TryValidate(string? ticket, out MediaUploadTicketPayload? payload)
        {
            payload = null;
            return false;
        }

        public void MarkConsumed(Guid ticketId, DateTimeOffset expiresAtUtc) { }
    }

    private sealed class FakeOAuthSettings : IOAuthSettings
    {
        public string PublicBaseUrl => "https://note.example.com/";
        public string WebBaseUrl => "https://note.example.com";
        public string McpResourceUri => "https://note.example.com/mcp";
        public TimeSpan AccessTokenLifetime => TimeSpan.FromHours(1);
        public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(30);
        public TimeSpan AuthorizationCodeLifetime => TimeSpan.FromMinutes(5);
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
