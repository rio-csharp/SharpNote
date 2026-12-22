using System.Globalization;
using System.Text;

namespace SharpNote.Domain.Notebooks;

public static class NotebookIcon
{
    public const int MaxLength = 64;

    public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool IsValid(string? value)
    {
        var normalized = Normalize(value);
        if (normalized is null)
        {
            return true;
        }

        if (normalized.Length > MaxLength || normalized.Contains('\0'))
        {
            return false;
        }

        var enumerator = StringInfo.GetTextElementEnumerator(normalized);
        if (!enumerator.MoveNext())
        {
            return false;
        }

        var element = enumerator.GetTextElement();
        if (enumerator.MoveNext())
        {
            return false;
        }

        return IsEmojiElement(element);
    }

    private static bool IsEmojiElement(string element)
    {
        var runes = element.EnumerateRunes().ToArray();
        if (runes.Length == 0)
        {
            return false;
        }

        // Keycap sequence: [0-9#*], optional VS16, combining enclosing keycap
        if (
            runes.Length is 2 or 3
            && runes[^1].Value == 0x20E3
            && (runes[0].Value is >= '0' and <= '9' or '#' or '*')
            && (runes.Length == 2 || runes[1].Value == 0xFE0F)
        )
        {
            return true;
        }

        // Flag sequence: two regional indicator symbols
        if (runes.Length == 2 && IsRegionalIndicator(runes[0]) && IsRegionalIndicator(runes[1]))
        {
            return true;
        }

        return runes.Any(IsEmojiBaseRune);
    }

    private static bool IsRegionalIndicator(Rune rune) => rune.Value is >= 0x1F1E6 and <= 0x1F1FF;

    private static bool IsEmojiBaseRune(Rune rune)
    {
        var v = rune.Value;
        return v
            is (>= 0x1F000 and <= 0x1FAFF)
                or (>= 0x2600 and <= 0x27BF)
                or (>= 0x2300 and <= 0x23FF)
                or (>= 0x2B00 and <= 0x2BFF)
                or (>= 0x25A0 and <= 0x25FF)
                or (>= 0x2194 and <= 0x21AA)
                or 0x00A9
                or 0x00AE
                or 0x203C
                or 0x2049
                or 0x2122
                or 0x2139
                or 0x2934
                or 0x2935
                or 0x3030
                or 0x303D
                or 0x3297
                or 0x3299;
    }
}
