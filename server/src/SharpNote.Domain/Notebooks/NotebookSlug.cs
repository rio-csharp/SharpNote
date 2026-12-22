using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SharpNote.Domain.Notebooks;

public static partial class NotebookSlug
{
    public const int MaxLength = 60;
    private const string RandomAlphabet = "abcdefghijklmnopqrstuvwxyz0123456789";
    private const int RandomSuffixLength = 6;
    private const int FallbackRandomLength = 8;

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? string.Empty;

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MaxLength && ValidSlugPattern.IsMatch(value);

    public static string GenerateFromTitle(string title)
    {
        var decomposed = title.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(Math.Min(title.Length, MaxLength));
        var previousDash = true;

        foreach (var ch in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (ch is >= 'A' and <= 'Z')
            {
                builder.Append((char)(ch + ('a' - 'A')));
                previousDash = false;
            }
            else if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(ch);
                previousDash = false;
            }
            else if (!previousDash)
            {
                builder.Append('-');
                previousDash = true;
            }

            if (builder.Length >= MaxLength)
            {
                break;
            }
        }

        var slug = builder.ToString().Trim('-');
        return slug.Length > 0 ? slug : GenerateFallback();
    }

    public static string GenerateFallback() => $"nb-{RandomNumberGenerator.GetString(RandomAlphabet, FallbackRandomLength)}";

    public static string AppendRandomSuffix(string baseSlug)
    {
        var suffix = RandomNumberGenerator.GetString(RandomAlphabet, RandomSuffixLength);
        var maxBaseLength = MaxLength - suffix.Length - 1;
        var trimmedBase = baseSlug.Length > maxBaseLength ? baseSlug[..maxBaseLength].TrimEnd('-') : baseSlug;
        return string.IsNullOrEmpty(trimmedBase) ? suffix : $"{trimmedBase}-{suffix}";
    }

    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ValidSlugPattern { get; }
}
