using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Pronunciations;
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
    private int _existsCallCount;
    public ConcurrentDictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
    public int ExistsCallCount => Volatile.Read(ref _existsCallCount);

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
        Interlocked.Increment(ref _existsCallCount);
        return Task.FromResult(Files.ContainsKey(storageKey));
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        Files.TryRemove(storageKey, out _);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryWordPronunciationRepository : IWordPronunciationRepository
{
    private readonly ConcurrentDictionary<string, WordPronunciation> _words = new(StringComparer.Ordinal);
    private readonly Dictionary<DateOnly, int> _usage = [];
    private readonly Lock _usageLock = new();

    public Task<WordPronunciation?> FindByNormalizedWordAsync(string normalizedWord, CancellationToken cancellationToken) =>
        Task.FromResult(_words.GetValueOrDefault(normalizedWord));

    public Task<IReadOnlyDictionary<string, WordPronunciation>> FindByNormalizedWordsAsync(
        IReadOnlyCollection<string> normalizedWords,
        CancellationToken cancellationToken
    )
    {
        var result = new Dictionary<string, WordPronunciation>(StringComparer.Ordinal);
        foreach (var word in normalizedWords)
        {
            if (_words.TryGetValue(word, out var entry))
            {
                result[word] = entry;
            }
        }

        return Task.FromResult<IReadOnlyDictionary<string, WordPronunciation>>(result);
    }

    public Task<bool> TryConsumeDailyQuotaAsync(DateOnly dateUtc, int dailyLimit, CancellationToken cancellationToken)
    {
        if (dailyLimit <= 0)
        {
            return Task.FromResult(false);
        }

        lock (_usageLock)
        {
            var current = _usage.GetValueOrDefault(dateUtc);
            if (current >= dailyLimit)
            {
                return Task.FromResult(false);
            }

            _usage[dateUtc] = current + 1;
            return Task.FromResult(true);
        }
    }

    public void Add(WordPronunciation entry) => _words[entry.NormalizedWord] = entry;
}

internal sealed class PronunciationResolverScopeFactory(Func<WordPronunciationResolver> createResolver) : IServiceScopeFactory
{
    private int _scopeCreatedCount;

    public int ScopeCreatedCount => Volatile.Read(ref _scopeCreatedCount);

    public IServiceScope CreateScope()
    {
        Interlocked.Increment(ref _scopeCreatedCount);
        return new Scope(createResolver());
    }

    private sealed class Scope(WordPronunciationResolver resolver) : IServiceScope
    {
        public IServiceProvider ServiceProvider { get; } = new Provider(resolver);

        public void Dispose() { }
    }

    private sealed class Provider(WordPronunciationResolver resolver) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(WordPronunciationResolver) ? resolver : null;
    }
}
