using System.Text.Json;
using Microsoft.Extensions.Logging;
using SharpNote.Application.Pronunciations;
using SharpNote.Application.Pronunciations.Abstractions;

namespace SharpNote.Infrastructure.Pronunciations;

internal sealed class MerriamWebsterPronunciationProvider : IPronunciationProvider, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly PronunciationOptions _options;
    private readonly ILogger<MerriamWebsterPronunciationProvider> _logger;

    public MerriamWebsterPronunciationProvider(PronunciationOptions options, ILogger<MerriamWebsterPronunciationProvider> logger)
    {
        _options = options;
        _logger = logger;
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) };
        _httpClient = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
    }

    public string Name => "merriam-webster";

    public void Dispose() => _httpClient.Dispose();

    public async Task<PronunciationLookupResult> LookupAsync(string normalizedWord, CancellationToken cancellationToken)
    {
        var dictionary = string.IsNullOrWhiteSpace(_options.Dictionary) ? "collegiate" : _options.Dictionary.Trim().ToLowerInvariant();
        var lookupUrl =
            $"https://www.dictionaryapi.com/api/v3/references/{dictionary}/json/{Uri.EscapeDataString(normalizedWord)}?key={Uri.EscapeDataString(_options.ApiKey)}";

        try
        {
            using var response = await _httpClient.GetAsync(lookupUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Merriam-Webster lookup failed for {Word} with HTTP {StatusCode}",
                    normalizedWord,
                    (int)response.StatusCode
                );
                return PronunciationLookupResult.FailedResult();
            }

            var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(rawJson);

            if (!TryExtractPronunciation(doc.RootElement, out var audioId, out var phonetic))
            {
                return PronunciationLookupResult.NotFoundResult(rawJson);
            }

            var audioUrl = BuildAudioUrl(audioId);
            using var audioResponse = await _httpClient.GetAsync(audioUrl, cancellationToken);
            if (!audioResponse.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Merriam-Webster audio download failed for {Word} ({AudioId}) with HTTP {StatusCode}",
                    normalizedWord,
                    audioId,
                    (int)audioResponse.StatusCode
                );
                return PronunciationLookupResult.FailedResult();
            }

            var audioBytes = await audioResponse.Content.ReadAsByteArrayAsync(cancellationToken);
            if (audioBytes.Length == 0)
            {
                return PronunciationLookupResult.FailedResult();
            }

            return PronunciationLookupResult.FoundResult(normalizedWord, phonetic, audioBytes, "audio/mpeg", rawJson);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Merriam-Webster lookup exception for {Word}", normalizedWord);
            return PronunciationLookupResult.FailedResult();
        }
    }

    internal static bool TryExtractPronunciation(JsonElement root, out string audioId, out string? phonetic)
    {
        audioId = string.Empty;
        phonetic = null;

        if (root.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var entry in root.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (
                entry.TryGetProperty("hwi", out var hwi)
                && hwi.ValueKind == JsonValueKind.Object
                && hwi.TryGetProperty("prs", out var prs)
                && prs.ValueKind == JsonValueKind.Array
            )
            {
                foreach (var pr in prs.EnumerateArray())
                {
                    if (pr.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    if (
                        pr.TryGetProperty("sound", out var sound)
                        && sound.ValueKind == JsonValueKind.Object
                        && sound.TryGetProperty("audio", out var audioEl)
                        && audioEl.ValueKind == JsonValueKind.String
                    )
                    {
                        var candidate = audioEl.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(candidate) && IsSafeAudioId(candidate))
                        {
                            audioId = candidate;
                            if (pr.TryGetProperty("mw", out var mwEl) && mwEl.ValueKind == JsonValueKind.String)
                            {
                                phonetic = mwEl.GetString()?.Trim();
                            }

                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    internal static string BuildAudioUrl(string audioId)
    {
        var subdir = ResolveSubdirectory(audioId);
        return $"https://media.merriam-webster.com/audio/prons/en/us/mp3/{subdir}/{Uri.EscapeDataString(audioId)}.mp3";
    }

    private static bool IsSafeAudioId(string audioId) =>
        audioId.Length <= 128 && audioId.All(ch => ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '-');

    internal static string ResolveSubdirectory(string audioId)
    {
        if (audioId.StartsWith("bix", StringComparison.Ordinal))
        {
            return "bix";
        }

        if (audioId.StartsWith("gg", StringComparison.Ordinal))
        {
            return "gg";
        }

        var first = audioId[0];
        if (!char.IsLetter(first))
        {
            return "number";
        }

        return char.ToLowerInvariant(first).ToString();
    }
}
