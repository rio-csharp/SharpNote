using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.Abstractions;

public interface IMediaAssetRepository
{
    Task<MediaAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<MediaAsset>> FindByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<MediaAsset?> FindLocalBySha256Async(string sha256, CancellationToken cancellationToken);

    Task<long> GetTotalLocalStorageBytesAsync(CancellationToken cancellationToken);

    Task<int> CountLocalByStorageKeyAsync(string storageKey, CancellationToken cancellationToken);

    void Add(MediaAsset asset);

    void Remove(MediaAsset asset);
}
