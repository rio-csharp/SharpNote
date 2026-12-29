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
        var handler = new GetWordPronunciationsQueryHandler(resolver);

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
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryPronunciationMediaStorage();
        var provider = new DictionaryPronunciationProvider(
            new Dictionary<string, PronunciationLookupResult>(StringComparer.Ordinal)
            {
                ["apple"] = PronunciationLookupResult.FoundResult("apple", "ˈa-pəl", [1, 2, 3], "audio/mpeg", SampleRawPayload),
            }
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
        var handler = new GetWordPronunciationsQueryHandler(resolver);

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
        var resolver = new WordPronunciationResolver(
            new InMemoryWordPronunciationRepository(),
            provider,
            new InMemoryPronunciationMediaStorage(),
            new FakePronunciationUnitOfWork(),
            new PronunciationOptions
            {
                Enabled = true,
                ApiKey = "test-key",
                DailyLimit = 1000,
            },
            TimeProvider.System
        );
        var handler = new GetWordPronunciationsQueryHandler(resolver);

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
    public async Task Rejects_empty_batch_and_batches_exceeding_max_size()
    {
        var resolver = new WordPronunciationResolver(
            new InMemoryWordPronunciationRepository(),
            new DictionaryPronunciationProvider(new Dictionary<string, PronunciationLookupResult>()),
            new InMemoryPronunciationMediaStorage(),
            new FakePronunciationUnitOfWork(),
            new PronunciationOptions
            {
                Enabled = true,
                ApiKey = "test-key",
                DailyLimit = 1000,
            },
            TimeProvider.System
        );
        var handler = new GetWordPronunciationsQueryHandler(resolver);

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

    private sealed class DictionaryPronunciationProvider(IReadOnlyDictionary<string, PronunciationLookupResult> results)
        : IPronunciationProvider
    {
        public int CallCount { get; private set; }

        public string Name => "merriam-webster";

        public Task<PronunciationLookupResult> LookupAsync(string normalizedWord, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(
                results.TryGetValue(normalizedWord, out var result) ? result : PronunciationLookupResult.NotFoundResult()
            );
        }
    }
}
