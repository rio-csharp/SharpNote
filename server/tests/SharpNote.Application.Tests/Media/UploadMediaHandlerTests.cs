using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.DeleteMedia;
using SharpNote.Application.Media.GetMediaContent;
using SharpNote.Application.Media.GetMediaQuota;
using SharpNote.Application.Media.Shared;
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
    private static MediaOptions CreateOptions(long maxTotal = 1024, long maxFile = 512, long dailyLimit = 0) =>
        new()
        {
            Endpoint = "https://account.r2.cloudflarestorage.com",
            Bucket = "test-bucket",
            Region = "auto",
            AccessKeyId = "ak",
            SecretAccessKey = "sk",
            ForcePathStyle = true,
            MaxTotalStorageBytes = maxTotal,
            MaxFileSizeBytes = maxFile,
            DailyUploadLimitBytes = dailyLimit,
        };

    [Fact]
    public async Task Upload_image_stores_file_with_unique_key_and_returns_url()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
            new FakeNotebookRepository(),
            repo,
            storage,
            new FakeUnitOfWork(),
            CreateOptions(),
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
        Assert.Equal("image/png", storage.ContentTypes.Values.Single());
    }

    [Fact]
    public async Task Duplicate_upload_gets_distinct_storage_keys_and_counts_against_user_quota()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
            new FakeNotebookRepository(),
            repo,
            storage,
            new FakeUnitOfWork(),
            CreateOptions(maxTotal: 100, maxFile: 100),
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
        Assert.Equal(2, storage.Files.Count);
        Assert.Equal(bytes.Length * 2, await repo.GetUserStorageBytesAsync(user.Id, default));
    }

    [Fact]
    public async Task Upload_rejects_with_503_when_instance_storage_limit_is_exceeded()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
            new FakeNotebookRepository(),
            repo,
            storage,
            new FakeUnitOfWork(),
            CreateOptions(maxTotal: 10, maxFile: 10),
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
        Assert.Equal("media.instance_storage_limit_reached", second.Error!.Code);
        Assert.Single(storage.Files);
    }

    [Fact]
    public async Task Upload_cleans_up_object_when_metadata_save_fails()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
            new FakeNotebookRepository(),
            repo,
            storage,
            new FakeUnitOfWork { SaveFailure = new InvalidOperationException("DB down") },
            CreateOptions(),
            TimeProvider.System
        );

        var bytes = new byte[] { 1, 2, 3, 4 };
        using var s = new MemoryStream(bytes);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.Handle(new UploadMediaCommand("a.mp3", "audio/mpeg", bytes.Length, s, MediaKind.Audio), default)
        );
        Assert.Empty(storage.Files);
    }

    [Fact]
    public async Task Upload_returns_503_when_r2_write_fails()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage { FailSave = true };
        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
            new FakeNotebookRepository(),
            repo,
            storage,
            new FakeUnitOfWork(),
            CreateOptions(),
            TimeProvider.System
        );

        var bytes = new byte[] { 1, 2, 3, 4 };
        using var s = new MemoryStream(bytes);
        var result = await handler.Handle(new UploadMediaCommand("a.mp3", "audio/mpeg", bytes.Length, s, MediaKind.Audio), default);
        Assert.False(result.IsSuccess);
        Assert.Equal("media.storage_unavailable", result.Error!.Code);
        Assert.Empty(storage.Files);
    }

    [Fact]
    public async Task GetMediaContent_returns_not_modified_without_reading_storage_when_etag_matches_after_auth()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var asset = MediaAsset.Create(
            user.Id,
            MediaKind.Image,
            "media/test.png",
            "test.png",
            "image/png",
            4,
            "abc123",
            DateTimeOffset.UtcNow
        );
        repo.Add(asset);
        storage.Files[asset.StorageKey] = [1, 2, 3, 4];

        var handler = new GetMediaContentQueryHandler(new FakeCurrentUserService(user), repo, storage, new AllowAccessEvaluator(true));

        var result = await handler.Handle(new GetMediaContentQuery(asset.Id, IfNoneMatch: "\"abc123\""), default);
        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.NotModified);
        Assert.Null(result.Value.Content);
        Assert.Equal(0, storage.ReadCount);

        var deniedHandler = new GetMediaContentQueryHandler(
            new FakeCurrentUserService(user),
            repo,
            storage,
            new AllowAccessEvaluator(false)
        );
        var denied = await deniedHandler.Handle(new GetMediaContentQuery(asset.Id, IfNoneMatch: "\"abc123\""), default);
        Assert.False(denied.IsSuccess);
        Assert.Equal("media.not_found", denied.Error!.Code);
    }

    [Fact]
    public async Task Quota_returns_per_user_usage_and_limits()
    {
        var alice = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var bob = User.Create("bob", "bob@example.com", "Bob", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        repo.Add(MediaAsset.Create(alice.Id, MediaKind.Image, "media/1.png", "1.png", "image/png", 100, "sha1", DateTimeOffset.UtcNow));
        repo.Add(MediaAsset.Create(bob.Id, MediaKind.Image, "media/2.png", "2.png", "image/png", 250, "sha2", DateTimeOffset.UtcNow));

        var handler = new GetMediaQuotaQueryHandler(
            new FakeCurrentUserService(alice),
            repo,
            CreateOptions(maxTotal: 10_000, maxFile: 5_000_000)
        );
        var result = await handler.Handle(new GetMediaQuotaQuery(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(100, result.Value!.UsedBytes);
        Assert.Equal(alice.StorageQuotaBytes, result.Value.MaxTotalBytes);
        Assert.Equal(alice.StorageQuotaBytes - 100, result.Value.RemainingBytes);
        Assert.Equal(5_000_000, result.Value.MaxFileSizeBytes);
    }

    [Fact]
    public async Task Delete_removes_metadata_and_storage_object()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage();
        var asset = MediaAsset.Create(user.Id, MediaKind.Image, "media/del.png", "del.png", "image/png", 4, "sha", DateTimeOffset.UtcNow);
        repo.Add(asset);
        storage.Files[asset.StorageKey] = [1, 2, 3, 4];

        var handler = new DeleteMediaCommandHandler(new FakeCurrentUserService(user), repo, new FakeUnitOfWork(), TimeProvider.System);
        var result = await handler.Handle(new DeleteMediaCommand(asset.Id), default);

        Assert.True(result.IsSuccess);
        Assert.Null(await repo.FindByIdAsync(asset.Id, default));
        Assert.Contains(asset.StorageKey, repo.PendingDeletions);
    }

    [Fact]
    public async Task Upload_rejects_notebook_trashed_during_storage_upload()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var notebook = SharpNote.Domain.Notebooks.Notebook.Create(user.Id, "Notes", null, null, "notes", DateTimeOffset.UtcNow);
        var notebookRepo = new FakeNotebookRepository();
        notebookRepo.Notebooks.Add(notebook);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage { OnSave = () => notebook.MoveToTrash(DateTimeOffset.UtcNow) };

        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            notebookRepo,
            notebookRepo,
            repo,
            storage,
            new FakeUnitOfWork(),
            CreateOptions(),
            TimeProvider.System
        );

        var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
        await using var png = new MemoryStream(bytes);
        var result = await handler.Handle(
            new UploadMediaCommand("img.png", "image/png", bytes.Length, png, MediaKind.Image, NotebookId: notebook.Id),
            default
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(SharpNote.Application.Notebooks.NotebookErrors.InTrash.Code, result.Error!.Code);
        Assert.Empty(storage.Files);
    }

    [Fact]
    public async Task Upload_rejects_notebook_permanently_deleted_during_storage_upload()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var notebook = SharpNote.Domain.Notebooks.Notebook.Create(user.Id, "Notes", null, null, "notes", DateTimeOffset.UtcNow);
        var notebookRepo = new FakeNotebookRepository();
        notebookRepo.Notebooks.Add(notebook);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new InMemoryMediaStorage { OnSave = () => notebookRepo.Notebooks.Remove(notebook) };

        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            notebookRepo,
            notebookRepo,
            repo,
            storage,
            new FakeUnitOfWork(),
            CreateOptions(),
            TimeProvider.System
        );

        var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
        await using var png = new MemoryStream(bytes);
        var result = await handler.Handle(
            new UploadMediaCommand("img.png", "image/png", bytes.Length, png, MediaKind.Image, NotebookId: notebook.Id),
            default
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(SharpNote.Application.Notebooks.NotebookErrors.NotFound.Code, result.Error!.Code);
        Assert.Empty(storage.Files);
        Assert.Equal(0, await repo.GetTotalStorageBytesAsync(default));
    }

    [Fact]
    public async Task Upload_releases_db_failure_by_cleaning_up_and_handles_storage_timeout()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var repo = new InMemoryMediaAssetRepository();
        var storage = new TimeoutMediaStorage();
        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
            new FakeNotebookRepository(),
            repo,
            storage,
            new FakeUnitOfWork(),
            CreateOptions(),
            TimeProvider.System
        );

        var bytes = new byte[] { 1, 2, 3, 4 };
        using var stream = new MemoryStream(bytes);
        var result = await handler.Handle(
            new UploadMediaCommand("voice.mp3", "audio/mpeg", bytes.Length, stream, MediaKind.Audio, null, user.Id),
            default
        );

        Assert.False(result.IsSuccess);
        Assert.Equal("media.storage_unavailable", result.Error!.Code);
        Assert.Equal(0, await repo.GetTotalStorageBytesAsync(default));
    }

    private sealed class TimeoutMediaStorage : IMediaStorage
    {
        public Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken) =>
            throw new TaskCanceledException("Simulated HTTP timeout");

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
            throw new TaskCanceledException("Simulated HTTP timeout");

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Theory]
    [InlineData("note.md")]
    [InlineData("note.MD")]
    public void MediaFileRules_rejects_markdown_even_with_a_supported_media_type(string name)
    {
        Assert.False(MediaFileRules.TryResolve(name, "image/png", MediaKind.Image, out _, out _, out _, out _));
        var longName = new string('a', MediaAsset.MaxFileNameLength) + name;
        Assert.False(MediaFileRules.TryResolve(longName, "image/png", MediaKind.Image, out _, out _, out _, out _));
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
        var handler = new UploadMediaCommandHandler(
            new FakeCurrentUserService(user),
            new FakeUserRepository(user),
            new FakeNotebookRepository(),
            new FakeNotebookRepository(),
            repo,
            storage,
            new FakeUnitOfWork(),
            CreateOptions(),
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
    public async Task CreateMediaUploadTicketCommandHandler_builds_reusable_15_minute_upload_url_and_requires_notebookId()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var notebook = Notebook.Create(user.Id, "Notes", null, null, "notes", DateTimeOffset.UtcNow);
        var notebooks = new FakeNotebookRepository();
        notebooks.Seed(notebook);
        var notebookId = notebook.Id;
        var ticketService = new FakeTicketService();
        var handler = new CreateMediaUploadTicketCommandHandler(
            new FakeCurrentUserService(user),
            notebooks,
            ticketService,
            new FakeOAuthSettings(),
            CreateOptions(maxTotal: 1024, maxFile: 25 * 1024 * 1024)
        );

        var missingNotebook = await handler.Handle(new CreateMediaUploadTicketCommand(Guid.Empty, MediaKind.Audio), default);
        Assert.False(missingNotebook.IsSuccess);
        Assert.Equal("media.notebook_required", missingNotebook.Error!.Code);

        var result = await handler.Handle(new CreateMediaUploadTicketCommand(notebookId, MediaKind.Audio), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(TimeSpan.FromMinutes(15), ticketService.LastLifetime);
        Assert.Equal("https://note.example.com/api/media/ticket-upload", result.Value!.UploadUrl);
        Assert.Equal("/api/media/ticket-upload", result.Value.RelativeUploadUrl);
        Assert.Equal("X-Upload-Ticket", result.Value.TicketHeader);
        Assert.Equal("fake-ticket", result.Value.Ticket);
        Assert.Equal(Math.Min(user.MaxFileSizeBytes, 25 * 1024 * 1024), result.Value.MaxFileSizeBytes);
        Assert.Equal("POST", result.Value.Method);
        Assert.Equal("multipart/form-data", result.Value.ContentType);
        Assert.Equal("file", result.Value.FormField);
        Assert.Equal("audio", result.Value.Kind);
        Assert.Equal(notebookId, result.Value.NotebookId);
        Assert.Contains(".mp3", result.Value.AllowedExtensions);
        Assert.DoesNotContain(".png", result.Value.AllowedExtensions);
        Assert.DoesNotContain(".md", result.Value.AllowedExtensions);
        Assert.Contains("curl -X POST", result.Value.CurlExample);
        Assert.Contains("-H \"X-Upload-Ticket: fake-ticket\"", result.Value.CurlExample);
    }

    private sealed class AllowAccessEvaluator(bool allow) : IMediaAccessEvaluator
    {
        public Task<bool> CanReadAsync(
            MediaAsset asset,
            User? user,
            string? accessCode,
            CancellationToken cancellationToken,
            IDictionary<Guid, Notebook?>? notebookCache = null
        ) => Task.FromResult(allow);
    }

    private sealed class FakeUserRepository(User user) : IUserRepository
    {
        public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> UserNameExistsAsync(string userName, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == user.Id ? user : null);

        public Task<User?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) => FindByIdAsync(id, cancellationToken);

        public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) => Task.FromResult<User?>(null);

        public Task<User?> FindByUserNameAsync(string userName, CancellationToken cancellationToken) => Task.FromResult<User?>(null);

        public void Add(User item) { }

        public void UpdatePasswordHash(User item) { }
    }

    private sealed class FakeTicketService : IMediaUploadTicketService
    {
        public TimeSpan? LastLifetime { get; private set; }

        public IssuedMediaUploadTicket CreateTicket(Guid userId, MediaKind? kind, Guid notebookId, TimeSpan lifetime)
        {
            LastLifetime = lifetime;
            return new("fake-ticket", DateTimeOffset.UtcNow.Add(lifetime));
        }

        public bool TryValidate(string? ticket, out MediaUploadTicketPayload? payload)
        {
            payload = null;
            return false;
        }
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
        public Exception? SaveFailure { get; init; }

        public Task SaveChangesAsync(CancellationToken cancellationToken) =>
            SaveFailure is not null ? Task.FromException(SaveFailure) : Task.CompletedTask;

        public void DiscardChanges() { }

        public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ITransaction>(new FakeTransaction());
    }

    private sealed class FakeTransaction : ITransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class InMemoryMediaStorage : IMediaStorage
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        public Dictionary<string, string> ContentTypes { get; } = [];
        public bool FailSave { get; init; }
        public Action? OnSave { get; init; }
        public int ReadCount { get; private set; }

        public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
        {
            if (FailSave)
            {
                throw new HttpRequestException("R2 unavailable");
            }

            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken);
            Files[storageKey] = ms.ToArray();
            ContentTypes[storageKey] = contentType;
            OnSave?.Invoke();
        }

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
        {
            ReadCount++;
            return Task.FromResult<Stream?>(Files.TryGetValue(storageKey, out var bytes) ? new MemoryStream(bytes) : null);
        }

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

        public List<string> PendingDeletions { get; } = [];

        public Task<MediaAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_items.SingleOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<MediaAsset>> ListByNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaAsset>>(_items.Where(x => x.NotebookId == notebookId).ToList());

        public Task<long> GetUserStorageBytesAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
            Task.FromResult(_items.Where(x => x.OwnerUserId == ownerUserId).Sum(x => x.SizeBytes));

        public Task<long> GetTotalStorageBytesAsync(CancellationToken cancellationToken) => Task.FromResult(_items.Sum(x => x.SizeBytes));

        public Task<long> GetStorageBytesSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
            Task.FromResult(_items.Where(x => x.CreatedAtUtc >= sinceUtc).Sum(x => x.SizeBytes));

        public Task AcquireInstanceQuotaLockAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Add(MediaAsset asset) => _items.Add(asset);

        public void Remove(MediaAsset asset) => _items.Remove(asset);

        public void RemoveRange(IEnumerable<MediaAsset> assets)
        {
            foreach (var asset in assets.ToList())
            {
                _items.Remove(asset);
            }
        }

        public void EnqueueStorageDeletions(IEnumerable<string> storageKeys, DateTimeOffset nowUtc) =>
            PendingDeletions.AddRange(storageKeys);
    }
}
