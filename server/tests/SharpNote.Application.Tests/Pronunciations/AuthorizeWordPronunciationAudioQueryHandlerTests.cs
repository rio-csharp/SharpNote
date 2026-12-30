using SharpNote.Application.Pronunciations;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Application.Pronunciations.AuthorizeWordPronunciationAudio;

namespace SharpNote.Application.Tests.Pronunciations;

public sealed class AuthorizeWordPronunciationAudioQueryHandlerTests
{
    [Fact]
    public async Task Returns_audio_authorization_metadata_for_available_word()
    {
        var repo = new InMemoryWordPronunciationRepository();
        var storage = new InMemoryPronunciationMediaStorage();
        var provider = new StaticPronunciationProvider(
            PronunciationLookupResult.FoundResult("apple", "ˈa-pəl", [1, 2, 3, 4], "audio/mpeg")
        );
        var resolver = new WordPronunciationResolver(
            repo,
            provider,
            storage,
            new FakePronunciationUnitOfWork(),
            new PronunciationOptions
            {
                Enabled = true,
                ApiKey = "test-key",
                DailyLimit = 1000,
            },
            TimeProvider.System
        );
        var handler = new AuthorizeWordPronunciationAudioQueryHandler(resolver);

        var result = await handler.Handle(new AuthorizeWordPronunciationAudioQuery("apple"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.StartsWith("pronunciations/", result.Value!.StorageKey, StringComparison.Ordinal);
        Assert.Equal("audio/mpeg", result.Value.ContentType);
        Assert.Equal(64, result.Value.Sha256.Length);
        Assert.Equal(4, result.Value.SizeBytes);
    }

    [Fact]
    public async Task Returns_not_found_when_word_has_no_pronunciation()
    {
        var resolver = new WordPronunciationResolver(
            new InMemoryWordPronunciationRepository(),
            new StaticPronunciationProvider(PronunciationLookupResult.NotFoundResult()),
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
        var handler = new AuthorizeWordPronunciationAudioQueryHandler(resolver);

        var result = await handler.Handle(new AuthorizeWordPronunciationAudioQuery("missingword"), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("pronunciation.not_found", result.Error!.Code);
    }

    private sealed class StaticPronunciationProvider(PronunciationLookupResult result) : IPronunciationProvider
    {
        public string Name => "merriam-webster";

        public Task<PronunciationLookupResult> LookupAsync(string normalizedWord, CancellationToken cancellationToken) =>
            Task.FromResult(result);
    }
}
