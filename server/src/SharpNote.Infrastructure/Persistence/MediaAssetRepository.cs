using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class MediaAssetRepository(SharpNoteDbContext dbContext) : IMediaAssetRepository
{
    public Task<MediaAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.MediaAssets.SingleOrDefaultAsync(asset => asset.Id == id, cancellationToken);

    public async Task<IReadOnlyList<MediaAsset>> ListByNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        await dbContext.MediaAssets.Where(asset => asset.NotebookId == notebookId).ToListAsync(cancellationToken);

    public async Task<long> GetUserStorageBytesAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
        await dbContext
            .MediaAssets.AsNoTracking()
            .Where(asset => asset.OwnerUserId == ownerUserId)
            .SumAsync(asset => (long?)asset.SizeBytes, cancellationToken)
        ?? 0L;

    public async Task<long> GetTotalStorageBytesAsync(CancellationToken cancellationToken) =>
        await dbContext.MediaAssets.AsNoTracking().SumAsync(asset => (long?)asset.SizeBytes, cancellationToken) ?? 0L;

    // Counts currently existing media created since sinceUtc (intentional: tracks retained daily growth, not deleted traffic).
    public async Task<long> GetStorageBytesSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
        await dbContext
            .MediaAssets.AsNoTracking()
            .Where(asset => asset.CreatedAtUtc >= sinceUtc)
            .SumAsync(asset => (long?)asset.SizeBytes, cancellationToken)
        ?? 0L;

    public Task AcquireInstanceQuotaLockAsync(CancellationToken cancellationToken) =>
        dbContext.Database.IsRelational()
            ? dbContext.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(734019283746519201);", cancellationToken)
            : Task.CompletedTask;

    public void Add(MediaAsset asset) => dbContext.MediaAssets.Add(asset);

    public void Remove(MediaAsset asset) => dbContext.MediaAssets.Remove(asset);

    public void RemoveRange(IEnumerable<MediaAsset> assets) => dbContext.MediaAssets.RemoveRange(assets);

    public void EnqueueStorageDeletions(IEnumerable<string> storageKeys, DateTimeOffset nowUtc)
    {
        foreach (var key in storageKeys)
        {
            dbContext.PendingMediaDeletions.Add(PendingMediaDeletion.Create(key, nowUtc));
        }
    }
}
