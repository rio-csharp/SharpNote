using System.Text.Json;

namespace SharpNote.Application.Pronunciations;

public static class MerriamWebsterPayloadParser
{
    public static IReadOnlyList<WordDefinitionEntry> ExtractEntries(string? rawPayloadJson)
    {
        if (string.IsNullOrWhiteSpace(rawPayloadJson))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(rawPayloadJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var results = new List<WordDefinitionEntry>();
            foreach (var entry in doc.RootElement.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (!entry.TryGetProperty("shortdef", out var shortDefEl) || shortDefEl.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var definitions = new List<string>();
                foreach (var defEl in shortDefEl.EnumerateArray())
                {
                    if (defEl.ValueKind == JsonValueKind.String)
                    {
                        var text = defEl.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(text))
                        {
                            definitions.Add(text);
                        }
                    }
                }

                if (definitions.Count == 0)
                {
                    continue;
                }

                string? partOfSpeech = null;
                if (entry.TryGetProperty("fl", out var flEl) && flEl.ValueKind == JsonValueKind.String)
                {
                    var fl = flEl.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(fl))
                    {
                        partOfSpeech = fl;
                    }
                }

                string? phonetic = null;
                if (
                    entry.TryGetProperty("hwi", out var hwi)
                    && hwi.ValueKind == JsonValueKind.Object
                    && hwi.TryGetProperty("prs", out var prs)
                    && prs.ValueKind == JsonValueKind.Array
                )
                {
                    foreach (var pr in prs.EnumerateArray())
                    {
                        if (
                            pr.ValueKind == JsonValueKind.Object
                            && pr.TryGetProperty("mw", out var mwEl)
                            && mwEl.ValueKind == JsonValueKind.String
                        )
                        {
                            var mw = mwEl.GetString()?.Trim();
                            if (!string.IsNullOrEmpty(mw))
                            {
                                phonetic = mw;
                                break;
                            }
                        }
                    }
                }

                results.Add(new WordDefinitionEntry(partOfSpeech, phonetic, definitions));
            }

            return results;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
