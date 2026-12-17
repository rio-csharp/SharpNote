using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Pronunciations;

public static class PronunciationWordNormalizer
{
    public static bool TryNormalize(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        var chars = new List<char>(trimmed.Length);
        var lastWasSpace = false;

        foreach (var ch in trimmed)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace)
                {
                    chars.Add(' ');
                    lastWasSpace = true;
                }
                continue;
            }

            if (ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '-' or '\'')
            {
                chars.Add(char.ToLowerInvariant(ch));
                lastWasSpace = false;
                continue;
            }

            return false;
        }

        var result = new string(chars.ToArray()).Trim();
        if (result.Length == 0 || result.Length > WordPronunciation.MaxWordLength || !result.Any(c => c is >= 'a' and <= 'z'))
        {
            return false;
        }

        normalized = result;
        return true;
    }
}
