using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.Abstractions;

public interface IMediaAssetRepository
{
    Task<MediaAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<long> GetUserStorageBytesAsync(Guid ownerUserId, CancellationToken cancellationToken);

    Task<long> GetTotalStorageBytesAsync(CancellationToken cancellationToken);

    Task<long> GetStorageBytesSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken);

    void Add(MediaAsset asset);

    void Remove(MediaAsset asset);
}
