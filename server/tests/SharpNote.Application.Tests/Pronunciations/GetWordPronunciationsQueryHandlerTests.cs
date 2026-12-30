using SharpNote.Application.Pronunciations;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Application.Pronunciations.GetWordPronunciations;

namespace SharpNote.Application.Tests.Pronunciations;

public sealed class GetWordPronunciationsQueryHandlerTests
{
    private const string SampleRawPayload = """
        [
          {
            "fl": "noun",
            "hwi": { "prs": [{ "mw": "ˈa-pəl" }] },
            "shortdef": ["the fleshy usually rounded red, yellow, or green edible pome fruit"]
          }
        ]
        """;

    [Fact]
    public async Task Resolves_multiple_words_deduplicates_and_isolates_partial_failures()
    {
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryPronunciationMediaStorage();
        var provider = new DictionaryPronunciationProvider(
            new Dictionary<string, PronunciationLookupResult>(StringComparer.Ordinal)
            {
                ["apple"] = PronunciationLookupResult.FoundResult("apple", "ˈa-pəl", [1, 2, 3], "audio/mpeg", SampleRawPayload),
                ["banana"] = PronunciationLookupResult.FoundResult("banana", "bə-ˈna-nə", [4, 5, 6], "audio/mpeg", SampleRawPayload),
            }
        );
        var handler = CreateHandler(repo, provider, storage);

        var result = await handler.Handle(
            new GetWordPronunciationsQuery(["  Apple ", "apple", "123!", "missingword", "banana"]),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        var items = result.Value!.Items;
        Assert.Equal(4, items.Count);

        Assert.Equal("  Apple ", items[0].Query);
        Assert.Null(items[0].ErrorCode);
        Assert.NotNull(items[0].Result);
        Assert.Equal("apple", items[0].Result!.Word);
        Assert.Equal("ˈa-pəl", items[0].Result!.Phonetic);
        Assert.Equal("/api/pronunciations/apple/audio", items[0].Result!.AudioUrl);
        Assert.Single(items[0].Result!.Entries);

        Assert.Equal("123!", items[1].Query);
        Assert.Null(items[1].Result);
        Assert.Equal("pronunciation.invalid_word", items[1].ErrorCode);

        Assert.Equal("missingword", items[2].Query);
        Assert.Null(items[2].Result);
        Assert.Equal("pronunciation.not_found", items[2].ErrorCode);

        Assert.Equal("banana", items[3].Query);
        Assert.Null(items[3].ErrorCode);
        Assert.NotNull(items[3].Result);
        Assert.Equal("banana", items[3].Result!.Word);

        Assert.Equal(3, provider.CallCount);
    }

    [Fact]
    public async Task Omits_definitions_when_include_definitions_is_false()
    {
        var provider = new DictionaryPronunciationProvider(
            new Dictionary<string, PronunciationLookupResult>(StringComparer.Ordinal)
            {
                ["apple"] = PronunciationLookupResult.FoundResult("apple", "ˈa-pəl", [1, 2, 3], "audio/mpeg", SampleRawPayload),
            }
        );
        var handler = CreateHandler(new InMemoryWordPronunciationRepository(), provider, new InMemoryPronunciationMediaStorage());

        var result = await handler.Handle(new GetWordPronunciationsQuery(["apple"], IncludeDefinitions: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!.Items);
        Assert.NotNull(item.Result);
        Assert.Equal("ˈa-pəl", item.Result!.Phonetic);
        Assert.Equal("/api/pronunciations/apple/audio", item.Result.AudioUrl);
        Assert.Empty(item.Result.Entries);
    }

    [Fact]
    public async Task Accepts_max_batch_size_unique_words_when_duplicates_push_raw_count_over_limit()
    {
        var uniqueWords = Enumerable
            .Range(0, GetWordPronunciationsQuery.MaxBatchSize)
            .Select(i => $"word{(char)('a' + (i / 26))}{(char)('a' + (i % 26))}")
            .ToArray();
        var provider = new DictionaryPronunciationProvider(
            uniqueWords.ToDictionary(
                word => word,
                word => PronunciationLookupResult.FoundResult(word, $"/{word}/", [1, 2, 3], "audio/mpeg"),
                StringComparer.Ordinal
            )
        );
        var handler = CreateHandler(new InMemoryWordPronunciationRepository(), provider, new InMemoryPronunciationMediaStorage());

        var inputWithDuplicates = uniqueWords.Concat(["  WORDAA ", uniqueWords[^1].ToUpperInvariant()]).ToArray();
        var result = await handler.Handle(
            new GetWordPronunciationsQuery(inputWithDuplicates, IncludeDefinitions: false),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(GetWordPronunciationsQuery.MaxBatchSize, result.Value!.Items.Count);
        Assert.All(result.Value.Items, item => Assert.NotNull(item.Result));
        Assert.Equal(GetWordPronunciationsQuery.MaxBatchSize, provider.CallCount);
    }

    [Fact]
    public async Task Resolves_multiple_words_concurrently_up_to_limit_while_preserving_order()
    {
        var words = new[] { "alpha", "bravo", "charlie", "delta", "echo", "foxtrot" };
        var provider = new BarrierPronunciationProvider(
            words.ToDictionary(
                word => word,
                word => PronunciationLookupResult.FoundResult(word, $"/{word}/", [1, 2, 3], "audio/mpeg"),
                StringComparer.Ordinal
            )
        );
        var (handler, scopeFactory) = CreateHandlerWithScopeFactory(
            new InMemoryWordPronunciationRepository(),
            provider,
            new InMemoryPronunciationMediaStorage()
        );

        var result = await handler.Handle(new GetWordPronunciationsQuery(words, IncludeDefinitions: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(words, result.Value!.Items.Select(item => item.Query).ToArray());
        Assert.InRange(provider.MaxObservedConcurrency, 2, GetWordPronunciationsQueryHandler.MaxConcurrency);
        Assert.Equal(words.Length, scopeFactory.ScopeCreatedCount);
    }

    [Fact]
    public async Task Reuses_request_scope_for_cached_hits_and_single_miss()
    {
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryPronunciationMediaStorage();
        var provider = new DictionaryPronunciationProvider(
            new Dictionary<string, PronunciationLookupResult>(StringComparer.Ordinal)
            {
                ["apple"] = PronunciationLookupResult.FoundResult("apple", "ˈa-pəl", [1, 2, 3], "audio/mpeg", SampleRawPayload),
                ["banana"] = PronunciationLookupResult.FoundResult("banana", "bə-ˈna-nə", [4, 5, 6], "audio/mpeg", SampleRawPayload),
            }
        );
        var (handler, scopeFactory) = CreateHandlerWithScopeFactory(repo, provider, storage);

        var first = await handler.Handle(new GetWordPronunciationsQuery(["apple"], IncludeDefinitions: false), CancellationToken.None);
        Assert.True(first.IsSuccess);
        Assert.Equal(0, scopeFactory.ScopeCreatedCount);

        var second = await handler.Handle(
            new GetWordPronunciationsQuery(["apple", "banana", "123!"], IncludeDefinitions: false),
            CancellationToken.None
        );
        Assert.True(second.IsSuccess);
        Assert.Equal(3, second.Value!.Items.Count);
        Assert.NotNull(second.Value.Items[0].Result);
        Assert.NotNull(second.Value.Items[1].Result);
        Assert.Equal("pronunciation.invalid_word", second.Value.Items[2].ErrorCode);
        Assert.Equal(0, scopeFactory.ScopeCreatedCount);
        Assert.Equal(2, provider.CallCount);
    }

    [Fact]
    public async Task Rejects_empty_batch_and_batches_exceeding_max_size()
    {
        var handler = CreateHandler(
            new InMemoryWordPronunciationRepository(),
            new DictionaryPronunciationProvider(new Dictionary<string, PronunciationLookupResult>()),
            new InMemoryPronunciationMediaStorage()
        );

        var emptyResult = await handler.Handle(new GetWordPronunciationsQuery([]), CancellationToken.None);
        Assert.False(emptyResult.IsSuccess);
        Assert.Equal("pronunciation.empty_batch", emptyResult.Error!.Code);

        var tooManyWords = Enumerable
            .Range(0, GetWordPronunciationsQuery.MaxBatchSize + 1)
            .Select(i => $"word{(char)('a' + (i / 26))}{(char)('a' + (i % 26))}")
            .ToArray();
        var overflowResult = await handler.Handle(new GetWordPronunciationsQuery(tooManyWords), CancellationToken.None);
        Assert.False(overflowResult.IsSuccess);
        Assert.Equal("pronunciation.batch_limit_exceeded", overflowResult.Error!.Code);
    }

    private static GetWordPronunciationsQueryHandler CreateHandler(
        InMemoryWordPronunciationRepository repo,
        IPronunciationProvider provider,
        InMemoryPronunciationMediaStorage storage
    ) => CreateHandlerWithScopeFactory(repo, provider, storage).Handler;

    private static (
        GetWordPronunciationsQueryHandler Handler,
        PronunciationResolverScopeFactory ScopeFactory
    ) CreateHandlerWithScopeFactory(
        InMemoryWordPronunciationRepository repo,
        IPronunciationProvider provider,
        InMemoryPronunciationMediaStorage storage
    )
    {
        var options = new PronunciationOptions
        {
            Enabled = true,
            ApiKey = "test-key",
            DailyLimit = 1000,
        };
        WordPronunciationResolver CreateResolver() =>
            new(repo, provider, storage, new FakePronunciationUnitOfWork(), options, TimeProvider.System);

        var scopeFactory = new PronunciationResolverScopeFactory(CreateResolver);
        var handler = new GetWordPronunciationsQueryHandler(repo, CreateResolver(), scopeFactory, TimeProvider.System);
        return (handler, scopeFactory);
    }

    private sealed class DictionaryPronunciationProvider(IReadOnlyDictionary<string, PronunciationLookupResult> results)
        : IPronunciationProvider
    {
        private int _callCount;
        public int CallCount => Volatile.Read(ref _callCount);

        public string Name => "merriam-webster";

        public Task<PronunciationLookupResult> LookupAsync(string normalizedWord, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            return Task.FromResult(
                results.TryGetValue(normalizedWord, out var result) ? result : PronunciationLookupResult.NotFoundResult()
            );
        }
    }

    private sealed class BarrierPronunciationProvider(IReadOnlyDictionary<string, PronunciationLookupResult> results)
        : IPronunciationProvider
    {
        private readonly TaskCompletionSource _twoEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _active;
        private int _maxObserved;

        public int MaxObservedConcurrency => Volatile.Read(ref _maxObserved);

        public string Name => "merriam-webster";

        public async Task<PronunciationLookupResult> LookupAsync(string normalizedWord, CancellationToken cancellationToken)
        {
            var current = Interlocked.Increment(ref _active);
            while (true)
            {
                var snapshot = Volatile.Read(ref _maxObserved);
                if (current <= snapshot || Interlocked.CompareExchange(ref _maxObserved, current, snapshot) == snapshot)
                {
                    break;
                }
            }

            if (current >= 2)
            {
                _twoEntered.TrySetResult();
            }

            try
            {
                await _twoEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
                return results.TryGetValue(normalizedWord, out var result) ? result : PronunciationLookupResult.NotFoundResult();
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }
    }
}
