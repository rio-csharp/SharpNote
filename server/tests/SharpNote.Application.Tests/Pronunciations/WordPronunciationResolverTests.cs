using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Pronunciations;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Tests.Pronunciations;

public sealed class WordPronunciationResolverTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Concurrent_insert_returns_the_winning_lookup_without_retrying_the_provider(bool found)
    {
        var repo = new InMemoryWordPronunciationRepository();
        var now = DateTimeOffset.UtcNow;
        var winner = found
            ? WordPronunciation.CreateAvailable("word", "word", null, "cached.mp3", "audio/mpeg", 1, new string('a', 64), "provider", now)
            : WordPronunciation.CreateNotFound("word", "provider", now);
        var unitOfWork = new FakeUnitOfWork
        {
            OnSave = () => repo.Add(winner),
            SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException(), "IX_WordPronunciations_NormalizedWord"),
        };
        var provider = new CountingPronunciationProvider(
            found ? PronunciationLookupResult.NotFoundResult() : PronunciationLookupResult.FoundResult("word", null, [1], "audio/mpeg")
        );
        var resolver = new WordPronunciationResolver(
            repo,
            provider,
            new InMemoryPronunciationMediaStorage(),
            unitOfWork,
            new PronunciationOptions { Enabled = true, DailyLimit = 1000 },
            TimeProvider.System
        );

        var result = await resolver.ResolveAsync("Word", default);

        Assert.Equal(1, provider.CallCount);
        Assert.Equal(1, unitOfWork.DiscardChangesCount);
        if (found)
        {
            Assert.Same(winner, result.Value);
        }
        else
        {
            Assert.Equal("pronunciation.not_found", result.Error!.Code);
        }
    }

    [Fact]
    public async Task First_lookup_persists_permanently_and_subsequent_lookups_never_call_provider_again()
    {
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryPronunciationMediaStorage();
        var provider = new CountingPronunciationProvider(
            PronunciationLookupResult.FoundResult("ephemeral", "i-ˈfem-rəl", [1, 2, 3, 4], "audio/mpeg")
        );
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1000,
        };
        var resolver = new WordPronunciationResolver(
            repo,
            provider,
            storage,
            new FakePronunciationUnitOfWork(),
            options,
            TimeProvider.System
        );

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
        var storage = new InMemoryPronunciationMediaStorage();
        var provider = new CountingPronunciationProvider(
            PronunciationLookupResult.FoundResult("ephemeral", "i-ˈfem-rəl", [1, 2, 3, 4], "audio/mpeg")
        );
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1000,
        };
        var resolver = new WordPronunciationResolver(
            repo,
            provider,
            storage,
            new FakePronunciationUnitOfWork(),
            options,
            TimeProvider.System
        );
        var audioHandler = new SharpNote.Application.Pronunciations.GetWordPronunciationAudio.GetWordPronunciationAudioQueryHandler(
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
        var storage = new InMemoryPronunciationMediaStorage();
        var provider = new CountingPronunciationProvider(PronunciationLookupResult.NotFoundResult());
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1000,
            NotFoundCacheDays = 7,
        };
        var resolver = new WordPronunciationResolver(
            repo,
            provider,
            storage,
            new FakePronunciationUnitOfWork(),
            options,
            TimeProvider.System
        );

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
        var storage = new InMemoryPronunciationMediaStorage();
        var provider = new CountingPronunciationProvider(PronunciationLookupResult.FoundResult("apple", "ˈa-pəl", [1, 2, 3], "audio/mpeg"));
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1,
        };
        var resolver = new WordPronunciationResolver(
            repo,
            provider,
            storage,
            new FakePronunciationUnitOfWork(),
            options,
            TimeProvider.System
        );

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
}
