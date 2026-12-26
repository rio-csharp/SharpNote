using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Pronunciations;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Tests.Pronunciations;

public sealed class WordPronunciationResolverTests
{
    [Fact]
    public async Task First_lookup_persists_permanently_and_subsequent_lookups_never_call_provider_again()
    {
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryMediaStorage();
        var provider = new CountingPronunciationProvider(
            PronunciationLookupResult.FoundResult("ephemeral", "i-ˈfem-rəl", [1, 2, 3, 4], "audio/mpeg")
        );
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1000,
        };
        var resolver = new WordPronunciationResolver(repo, provider, storage, new FakeUnitOfWork(), options, TimeProvider.System);

        var first = await resolver.ResolveAsync("  Ephemeral ", default);
        var second = await resolver.ResolveAsync("ephemeral", default);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal("ephemeral", first.Value!.NormalizedWord);
        Assert.Equal("i-ˈfem-rəl", first.Value.Phonetic);
        Assert.Equal(1, provider.CallCount);
        Assert.Single(storage.Files);
        Assert.Equal(1, storage.ExistsCallCount);
    }

    [Fact]
    public async Task Audio_handler_refetches_when_cached_object_stream_is_missing()
    {
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryMediaStorage();
        var provider = new CountingPronunciationProvider(
            PronunciationLookupResult.FoundResult("ephemeral", "i-ˈfem-rəl", [1, 2, 3, 4], "audio/mpeg")
        );
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1000,
        };
        var resolver = new WordPronunciationResolver(repo, provider, storage, new FakeUnitOfWork(), options, TimeProvider.System);
        var audioHandler = new SharpNote.Application.Pronunciations.GetWordPronunciationAudio.GetWordPronunciationAudioHandler(
            resolver,
            storage
        );

        var first = await audioHandler.Handle(
            new SharpNote.Application.Pronunciations.GetWordPronunciationAudio.GetWordPronunciationAudioQuery("ephemeral"),
            default
        );
        Assert.True(first.IsSuccess);
        first.Value!.Content.Dispose();
        Assert.Equal(1, provider.CallCount);

        storage.Files.Clear();

        var refetched = await audioHandler.Handle(
            new SharpNote.Application.Pronunciations.GetWordPronunciationAudio.GetWordPronunciationAudioQuery("ephemeral"),
            default
        );
        Assert.True(refetched.IsSuccess);
        refetched.Value!.Content.Dispose();
        Assert.Equal(2, provider.CallCount);
        Assert.Single(storage.Files);
    }

    [Fact]
    public async Task Not_found_word_is_negative_cached_within_window()
    {
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryMediaStorage();
        var provider = new CountingPronunciationProvider(PronunciationLookupResult.NotFoundResult());
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1000,
            NotFoundCacheDays = 7,
        };
        var resolver = new WordPronunciationResolver(repo, provider, storage, new FakeUnitOfWork(), options, TimeProvider.System);

        var first = await resolver.ResolveAsync("notarealwordxyz", default);
        var second = await resolver.ResolveAsync("notarealwordxyz", default);

        Assert.False(first.IsSuccess);
        Assert.False(second.IsSuccess);
        Assert.Equal("pronunciation.not_found", first.Error!.Code);
        Assert.Equal(1, provider.CallCount);
    }

    [Fact]
    public async Task Daily_limit_stops_upstream_calls_when_exhausted()
    {
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryMediaStorage();
        var provider = new CountingPronunciationProvider(PronunciationLookupResult.FoundResult("apple", "ˈa-pəl", [1, 2, 3], "audio/mpeg"));
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1,
        };
        var resolver = new WordPronunciationResolver(repo, provider, storage, new FakeUnitOfWork(), options, TimeProvider.System);

        var first = await resolver.ResolveAsync("apple", default);
        var second = await resolver.ResolveAsync("banana", default);

        Assert.True(first.IsSuccess);
        Assert.False(second.IsSuccess);
        Assert.Equal("pronunciation.daily_limit_reached", second.Error!.Code);
        Assert.Equal(1, provider.CallCount);
    }

    private sealed class CountingPronunciationProvider(PronunciationLookupResult result) : IPronunciationProvider
    {
        public int CallCount { get; private set; }

        public string Name => "merriam-webster";

        public Task<PronunciationLookupResult> LookupAsync(string normalizedWord, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void DiscardChanges() { }

        public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class InMemoryMediaStorage : IMediaStorage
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
            Task.FromResult<Stream?>(Files.TryGetValue(storageKey, out var bytes) ? new MemoryStream(bytes) : null);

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

    private sealed class InMemoryWordPronunciationRepository : IWordPronunciationRepository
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
}
