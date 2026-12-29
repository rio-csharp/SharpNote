using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Tests.Pronunciations;

internal sealed class FakePronunciationUnitOfWork : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void DiscardChanges() { }

    public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class InMemoryPronunciationMediaStorage : IMediaStorage
{
    public Dictionary<string, byte[]> Files { get; } = [];
    public int ExistsCallCount { get; private set; }

    public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, cancellationToken);
        Files[storageKey] = ms.ToArray();
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
        Task.FromResult<Stream?>(Files.TryGetValue(storageKey, out var bytes) ? new MemoryStream(bytes, writable: false) : null);

    public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken)
    {
        ExistsCallCount++;
        return Task.FromResult(Files.ContainsKey(storageKey));
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        Files.Remove(storageKey);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryWordPronunciationRepository : IWordPronunciationRepository
{
    private readonly Dictionary<string, WordPronunciation> _words = new(StringComparer.Ordinal);
    private readonly Dictionary<DateOnly, int> _usage = [];

    public Task<WordPronunciation?> FindByNormalizedWordAsync(string normalizedWord, CancellationToken cancellationToken) =>
        Task.FromResult(_words.GetValueOrDefault(normalizedWord));

    public Task<bool> TryConsumeDailyQuotaAsync(DateOnly dateUtc, int dailyLimit, CancellationToken cancellationToken)
    {
        if (dailyLimit <= 0)
        {
            return Task.FromResult(false);
        }

        var current = _usage.GetValueOrDefault(dateUtc);
        if (current >= dailyLimit)
        {
            return Task.FromResult(false);
        }

        _usage[dateUtc] = current + 1;
        return Task.FromResult(true);
    }

    public void Add(WordPronunciation entry) => _words[entry.NormalizedWord] = entry;
}
