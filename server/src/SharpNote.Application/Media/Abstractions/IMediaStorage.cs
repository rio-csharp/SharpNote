namespace SharpNote.Application.Media.Abstractions;

public interface IMediaStorage
{
    Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken);

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken);
}
