using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class MediaAssetRepository(SharpNoteDbContext dbContext) : IMediaAssetRepository
{
    public Task<MediaAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.MediaAssets.SingleOrDefaultAsync(asset => asset.Id == id, cancellationToken);

    public async Task<long> GetUserStorageBytesAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
        await dbContext
            .MediaAssets.AsNoTracking()
            .Where(asset => asset.OwnerUserId == ownerUserId)
            .SumAsync(asset => (long?)asset.SizeBytes, cancellationToken)
        ?? 0L;

    public async Task<long> GetTotalStorageBytesAsync(CancellationToken cancellationToken) =>
        await dbContext.MediaAssets.AsNoTracking().SumAsync(asset => (long?)asset.SizeBytes, cancellationToken) ?? 0L;

    public async Task<long> GetStorageBytesSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
        await dbContext
            .MediaAssets.AsNoTracking()
            .Where(asset => asset.CreatedAtUtc >= sinceUtc)
            .SumAsync(asset => (long?)asset.SizeBytes, cancellationToken)
        ?? 0L;

    public void Add(MediaAsset asset) => dbContext.MediaAssets.Add(asset);

    public void Remove(MediaAsset asset) => dbContext.MediaAssets.Remove(asset);
}
