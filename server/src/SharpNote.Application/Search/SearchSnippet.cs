namespace SharpNote.Application.Search;

internal static class SearchSnippet
{
    public const int DefaultMaxLength = 160;

    public static string Build(string text, string query, int maxLength = DefaultMaxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var normalized = CollapseWhitespace(text);
        if (normalized.Length <= maxLength)
        {
            return normalized;
        }

        var normalizedQuery = CollapseWhitespace(query);
        var matchIndex = normalizedQuery.Length == 0 ? -1 : normalized.IndexOf(normalizedQuery, StringComparison.OrdinalIgnoreCase);
        if (matchIndex < 0)
        {
            return normalized[..(maxLength - 1)].TrimEnd() + "…";
        }

        var leadContext = Math.Max(20, (maxLength - normalizedQuery.Length) / 3);
        var start = Math.Max(0, matchIndex - leadContext);
        var end = Math.Min(normalized.Length, start + maxLength);
        if (end - start < maxLength && start > 0)
        {
            start = Math.Max(0, end - maxLength);
        }

        var slice = normalized[start..end].Trim();
        var prefix = start > 0 ? "…" : string.Empty;
        var suffix = end < normalized.Length ? "…" : string.Empty;
        return $"{prefix}{slice}{suffix}";
    }

    private static string CollapseWhitespace(string input)
    {
        var buffer = new char[input.Length];
        var length = 0;
        var inWhitespace = false;

        foreach (var ch in input)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!inWhitespace && length > 0)
                {
                    buffer[length++] = ' ';
                    inWhitespace = true;
                }
            }
            else
            {
                buffer[length++] = ch;
                inWhitespace = false;
            }
        }

        if (length > 0 && buffer[length - 1] == ' ')
        {
            length--;
        }

        return new string(buffer, 0, length);
    }
}
