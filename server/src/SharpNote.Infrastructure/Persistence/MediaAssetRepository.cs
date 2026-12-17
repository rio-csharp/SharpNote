using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class MediaAssetRepository(SharpNoteDbContext dbContext) : IMediaAssetRepository
{
    public Task<MediaAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.MediaAssets.SingleOrDefaultAsync(asset => asset.Id == id, cancellationToken);

    public async Task<IReadOnlyList<MediaAsset>> FindByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await dbContext.MediaAssets.AsNoTracking().Where(asset => ids.Contains(asset.Id)).ToListAsync(cancellationToken);

    public Task<MediaAsset?> FindLocalBySha256Async(string sha256, CancellationToken cancellationToken) =>
        dbContext
            .MediaAssets.AsNoTracking()
            .Where(asset => asset.StorageProvider == MediaStorageProvider.Local && asset.Sha256 == sha256)
            .OrderBy(asset => asset.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<long> GetTotalLocalStorageBytesAsync(CancellationToken cancellationToken)
    {
        var sizes = await dbContext
            .MediaAssets.AsNoTracking()
            .Where(asset => asset.StorageProvider == MediaStorageProvider.Local)
            .GroupBy(asset => asset.StorageKey)
            .Select(group => group.Max(asset => asset.SizeBytes))
            .ToListAsync(cancellationToken);

        return sizes.Sum();
    }

    public Task<int> CountLocalByStorageKeyAsync(string storageKey, CancellationToken cancellationToken) =>
        dbContext.MediaAssets.CountAsync(
            asset => asset.StorageProvider == MediaStorageProvider.Local && asset.StorageKey == storageKey,
            cancellationToken
        );

    public void Add(MediaAsset asset) => dbContext.MediaAssets.Add(asset);

    public void Remove(MediaAsset asset) => dbContext.MediaAssets.Remove(asset);
}
