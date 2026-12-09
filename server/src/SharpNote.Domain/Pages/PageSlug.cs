using System.Text;
using System.Text.RegularExpressions;

namespace SharpNote.Domain.Pages;

public static partial class PageSlug
{
    public const int MaxLength = 80;

    public const string Fallback = "page";

    private const int MaxSuffixTextLength = 11;

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? string.Empty;

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MaxLength && ValidSlugPattern.IsMatch(value);

    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ValidSlugPattern { get; }

    public static string FromTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return Fallback;
        }

        var builder = new StringBuilder(Math.Min(title.Length, MaxLength));
        var previousWasDash = true;

        foreach (var ch in title.Trim())
        {
            var lower = char.ToLowerInvariant(ch);
            if (lower is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (builder.Length == MaxLength)
                {
                    break;
                }

                builder.Append(lower);
                previousWasDash = false;
            }
            else if (!previousWasDash && builder.Length < MaxLength)
            {
                builder.Append('-');
                previousWasDash = true;
            }
        }

        while (builder.Length > 0 && builder[^1] == '-')
        {
            builder.Length--;
        }

        return builder.Length > 0 ? builder.ToString() : Fallback;
    }

    public static string WithSuffix(string baseSlug, int suffix)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(suffix, 2);

        var suffixText = $"-{suffix}";
        var maxBaseLength = MaxLength - suffixText.Length;
        var trimmed = baseSlug.Length > maxBaseLength ? baseSlug[..maxBaseLength].TrimEnd('-') : baseSlug;
        if (string.IsNullOrEmpty(trimmed))
        {
            trimmed = Fallback;
        }

        return trimmed + suffixText;
    }

    public static string SuffixSearchPrefix(string baseSlug)
    {
        var maxBaseLength = MaxLength - MaxSuffixTextLength;
        if (baseSlug.Length <= maxBaseLength)
        {
            return baseSlug + "-";
        }

        var trimmed = baseSlug[..maxBaseLength].TrimEnd('-');
        return string.IsNullOrEmpty(trimmed) ? Fallback : trimmed;
    }
}
