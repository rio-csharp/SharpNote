using System.Text.RegularExpressions;

namespace SharpNote.Domain.Notebooks;

public static class NotebookSlug
{
    public const int MaxLength = 60;

    private const string ValidPattern = "^[a-z0-9]+(-[a-z0-9]+)*\\z";

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? string.Empty;

    public static bool IsValid(string? value)
        => !string.IsNullOrWhiteSpace(value)
            && value.Length <= MaxLength
            && Regex.IsMatch(value, ValidPattern, RegexOptions.CultureInvariant);
}
