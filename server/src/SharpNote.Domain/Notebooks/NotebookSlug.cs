using System.Text.RegularExpressions;

namespace SharpNote.Domain.Notebooks;

public static partial class NotebookSlug
{
    public const int MaxLength = 60;

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? string.Empty;

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MaxLength && ValidSlugPattern.IsMatch(value);

    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ValidSlugPattern { get; }
}
