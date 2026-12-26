using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SharpNote.Application;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.UploadMedia;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.DeleteNotebook;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Media;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Media;

public sealed class MediaLifecycleIntegrationTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Concurrent_uploads_by_two_users_cannot_exceed_instance_storage_limit()
    {
        database.SkipIfUnavailable();

        var suffix = Guid.CreateVersion7().ToString("N")[..10];
        var userA = User.Create($"ma_{suffix}", $"ma_{suffix}@example.com", "User A", "hash", BaseTime);
        var userB = User.Create($"mb_{suffix}", $"mb_{suffix}@example.com", "User B", "hash", BaseTime);

        await using (var seed = database.CreateContext())
        {
            seed.Users.AddRange(userA, userB);
            await seed.SaveChangesAsync();
        }

        long existingBytes;
        await using (var check = database.CreateContext())
        {
            existingBytes = await check.MediaAssets.SumAsync(asset => (long?)asset.SizeBytes) ?? 0L;
        }

        var payload = new byte[100];
        payload[0] = 137;
        payload[1] = 80;
        payload[2] = 78;
        payload[3] = 71;
        payload[4] = 13;
        payload[5] = 10;
        payload[6] = 26;
        payload[7] = 10;

        var options = new MediaOptions
        {
            Endpoint = "https://account.r2.cloudflarestorage.com",
            Bucket = "bucket",
            AccessKeyId = "key",
            SecretAccessKey = "secret",
            MaxTotalStorageBytes = existingBytes + 150,
            MaxFileSizeBytes = 1024,
            DailyUploadLimitBytes = 0,
        };

        var storage = new BarrierMediaStorage(expectedParticipants: 2);

        async Task<Result<MediaAssetResponse>> UploadForAsync(User user)
        {
            await using var context = database.CreateContext();
            await using var provider = BuildUploadProvider(context, user.Id, storage, options, new MutableClock(BaseTime));
            var handler = provider.GetRequiredService<IRequestHandler<UploadMediaCommand, Result<MediaAssetResponse>>>();
            await using var stream = new MemoryStream(payload);
            return await handler.Handle(
                new UploadMediaCommand("concurrent.png", "image/png", payload.Length, stream, MediaKind.Image, NotebookId: null),
                CancellationToken.None
            );
        }

        var results = await Task.WhenAll(UploadForAsync(userA), UploadForAsync(userB));

        var succeeded = results.Where(r => r.IsSuccess).ToList();
        var failed = results.Where(r => !r.IsSuccess).ToList();

        Assert.Single(succeeded);
        var failure = Assert.Single(failed);
        Assert.Equal("media.instance_storage_limit_reached", failure.Error!.Code);

        await using var verify = database.CreateContext();
        var persistedTotal = await verify.MediaAssets.SumAsync(asset => (long?)asset.SizeBytes) ?? 0L;
        Assert.Equal(existingBytes + payload.Length, persistedTotal);
        Assert.Single(storage.StoredKeys);
    }

    [Fact]
    public async Task Permanent_notebook_deletion_frees_quota_enqueues_and_deletes_storage_objects()
    {
        database.SkipIfUnavailable();

        var suffix = Guid.CreateVersion7().ToString("N")[..10];
        var owner = User.Create($"del_{suffix}", $"del_{suffix}@example.com", "Owner", "hash", BaseTime);
        var notebook = Notebook.Create(owner.Id, "Disposable", null, null, $"disp-{suffix}", BaseTime);
        notebook.MoveToTrash(BaseTime);

        var key1 = $"media/{owner.Id:N}/one-{suffix}.png";
        var key2 = $"media/{owner.Id:N}/two-{suffix}.mp3";
        var asset1 = MediaAsset.Create(
            owner.Id,
            MediaKind.Image,
            key1,
            "one.png",
            "image/png",
            256,
            new string('a', 64),
            BaseTime,
            notebook.Id
        );
        var asset2 = MediaAsset.Create(
            owner.Id,
            MediaKind.Audio,
            key2,
            "two.mp3",
            "audio/mpeg",
            512,
            new string('b', 64),
            BaseTime,
            notebook.Id
        );

        await using (var seed = database.CreateContext())
        {
            seed.Users.Add(owner);
            seed.Notebooks.Add(notebook);
            seed.MediaAssets.AddRange(asset1, asset2);
            await seed.SaveChangesAsync();
        }

        var storage = new RecordingMediaStorage([key1, key2]);
        var clock = new MutableClock(BaseTime.AddMinutes(1));

        await using (var deleteContext = database.CreateContext())
        {
            await using var provider = new ServiceCollection()
                .AddSharpNoteApplication()
                .AddSingleton<ICurrentUserAccessor>(new StubCurrentUser(owner.Id))
                .AddSingleton<IUserRepository>(new UserRepository(deleteContext))
                .AddSingleton<INotebookRepository>(new NotebookRepository(deleteContext))
                .AddSingleton<INotebookShareRepository>(new NotebookShareRepository(deleteContext))
                .AddSingleton<IMediaAssetRepository>(new MediaAssetRepository(deleteContext))
                .AddSingleton<IUnitOfWork>(new UnitOfWork(deleteContext, new PostgreSqlDbExceptionTranslator()))
                .AddSingleton<TimeProvider>(clock)
                .BuildServiceProvider();

            var handler = provider.GetRequiredService<IRequestHandler<DeleteNotebookCommand, Result>>();
            var result = await handler.Handle(new DeleteNotebookCommand(notebook.Id), CancellationToken.None);
            Assert.True(result.IsSuccess);
        }

        await using (var afterDelete = database.CreateContext())
        {
            Assert.Null(await afterDelete.Notebooks.FindAsync(notebook.Id));
            Assert.Empty(await afterDelete.MediaAssets.Where(a => a.OwnerUserId == owner.Id).ToListAsync());
            var queuedKeys = await afterDelete
                .PendingMediaDeletions.Where(p => p.StorageKey == key1 || p.StorageKey == key2)
                .Select(p => p.StorageKey)
                .ToListAsync();
            Assert.Equal(2, queuedKeys.Count);
        }

        await using var workerServices = BuildWorkerProvider(storage, clock);
        var worker = new PendingMediaDeletionWorker(
            workerServices.GetRequiredService<IServiceScopeFactory>(),
            clock,
            NullLogger<PendingMediaDeletionWorker>.Instance
        );

        var processed = await worker.ProcessBatchAsync(CancellationToken.None);
        Assert.True(processed >= 2);
        Assert.Contains(key1, storage.DeletedKeys);
        Assert.Contains(key2, storage.DeletedKeys);
        Assert.DoesNotContain(key1, storage.StoredKeys);
        Assert.DoesNotContain(key2, storage.StoredKeys);

        await using var afterSweep = database.CreateContext();
        Assert.Empty(await afterSweep.PendingMediaDeletions.Where(p => p.StorageKey == key1 || p.StorageKey == key2).ToListAsync());
    }

    [Fact]
    public async Task PendingMediaDeletionWorker_retries_failures_with_exponential_backoff_and_retains_failed_rows()
    {
        database.SkipIfUnavailable();

        var suffix = Guid.CreateVersion7().ToString("N")[..10];
        var key = $"media/retry-fail-{suffix}.png";
        var clock = new MutableClock(BaseTime);

        await using (var seed = database.CreateContext())
        {
            seed.PendingMediaDeletions.Add(PendingMediaDeletion.Create(key, BaseTime));
            await seed.SaveChangesAsync();
        }

        var storage = new AlwaysFailingDeleteStorage();
        await using var workerServices = BuildWorkerProvider(storage, clock);
        var worker = new PendingMediaDeletionWorker(
            workerServices.GetRequiredService<IServiceScopeFactory>(),
            clock,
            NullLogger<PendingMediaDeletionWorker>.Instance
        );

        await worker.ProcessBatchAsync(CancellationToken.None);
        Assert.Equal(1, storage.DeleteAttempts);

        await using (var check1 = database.CreateContext())
        {
            var row = await check1.PendingMediaDeletions.SingleAsync(p => p.StorageKey == key);
            Assert.Equal(1, row.Attempts);
            Assert.Equal(BaseTime.AddSeconds(30), row.NextAttemptAtUtc);
        }

        clock.Advance(TimeSpan.FromSeconds(29));
        await worker.ProcessBatchAsync(CancellationToken.None);
        Assert.Equal(1, storage.DeleteAttempts);

        clock.Advance(TimeSpan.FromSeconds(1));
        await worker.ProcessBatchAsync(CancellationToken.None);
        Assert.Equal(2, storage.DeleteAttempts);

        await using (var check2 = database.CreateContext())
        {
            var row = await check2.PendingMediaDeletions.SingleAsync(p => p.StorageKey == key);
            Assert.Equal(2, row.Attempts);
            Assert.Equal(BaseTime.AddSeconds(30 + 60), row.NextAttemptAtUtc);
        }

        clock.Advance(TimeSpan.FromSeconds(60));
        await worker.ProcessBatchAsync(CancellationToken.None);
        Assert.Equal(3, storage.DeleteAttempts);

        await using (var check3 = database.CreateContext())
        {
            var row = await check3.PendingMediaDeletions.SingleAsync(p => p.StorageKey == key);
            Assert.Equal(3, row.Attempts);
            Assert.Equal(BaseTime.AddSeconds(30 + 60 + 120), row.NextAttemptAtUtc);
        }
    }

    private ServiceProvider BuildWorkerProvider(IMediaStorage storage, TimeProvider clock) =>
        new ServiceCollection()
            .AddScoped(_ => database.CreateContext())
            .AddScoped<IUnitOfWork>(sp => new UnitOfWork(
                sp.GetRequiredService<SharpNoteDbContext>(),
                new PostgreSqlDbExceptionTranslator()
            ))
            .AddSingleton(storage)
            .AddSingleton(clock)
            .BuildServiceProvider();

    private static ServiceProvider BuildUploadProvider(
        SharpNoteDbContext context,
        Guid userId,
        IMediaStorage storage,
        MediaOptions options,
        TimeProvider clock
    ) =>
        new ServiceCollection()
            .AddSharpNoteApplication()
            .AddSingleton<ICurrentUserAccessor>(new StubCurrentUser(userId))
            .AddSingleton<IUserRepository>(new UserRepository(context))
            .AddSingleton<INotebookRepository>(new NotebookRepository(context))
            .AddSingleton<INotebookReadStore>(new NotebookReadStore(context))
            .AddSingleton<IMediaAssetRepository>(new MediaAssetRepository(context))
            .AddSingleton<IUnitOfWork>(new UnitOfWork(context, new PostgreSqlDbExceptionTranslator()))
            .AddSingleton(storage)
            .AddSingleton(options)
            .AddSingleton(clock)
            .BuildServiceProvider();

    private sealed class StubCurrentUser(Guid userId) : ICurrentUserAccessor
    {
        public Guid? UserId { get; } = userId;
    }

    private sealed class MutableClock(DateTimeOffset initial) : TimeProvider
    {
        private DateTimeOffset _now = initial;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class BarrierMediaStorage(int expectedParticipants) : IMediaStorage
    {
        private readonly ConcurrentDictionary<string, byte> _keys = new();
        private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public ICollection<string> StoredKeys => _keys.Keys;

        public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
        {
            _keys[storageKey] = 1;
            if (Interlocked.Increment(ref _arrived) >= expectedParticipants)
            {
                _allArrived.TrySetResult();
            }

            await _allArrived.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        }

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult<Stream?>(null);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult(_keys.ContainsKey(storageKey));

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            _keys.TryRemove(storageKey, out _);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingMediaStorage(IEnumerable<string> initialKeys) : IMediaStorage
    {
        private readonly ConcurrentDictionary<string, byte> _stored = new(initialKeys.Select(k => new KeyValuePair<string, byte>(k, 1)));
        private readonly ConcurrentBag<string> _deleted = [];

        public ICollection<string> StoredKeys => _stored.Keys;

        public IReadOnlyCollection<string> DeletedKeys => _deleted;

        public Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
        {
            _stored[storageKey] = 1;
            return Task.CompletedTask;
        }

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult<Stream?>(null);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult(_stored.ContainsKey(storageKey));

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            _stored.TryRemove(storageKey, out _);
            _deleted.Add(storageKey);
            return Task.CompletedTask;
        }
    }

    private sealed class AlwaysFailingDeleteStorage : IMediaStorage
    {
        private int _deleteAttempts;

        public int DeleteAttempts => _deleteAttempts;

        public Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult<Stream?>(null);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _deleteAttempts);
            throw new HttpRequestException("Simulated permanent R2 delete failure");
        }
    }
}
