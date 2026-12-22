using System.Buffers;
using System.Text;

namespace SharpNote.Domain.Notebooks;

public static class NotebookAccessCodeFormat
{
    public const int Length = 16;
    public const int GroupLength = 4;
    public const char Separator = '-';
    public const int FormattedLength = Length + (Length / GroupLength) - 1;

    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private static readonly SearchValues<char> AlphabetValues = SearchValues.Create(Alphabet);

    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Length);

        foreach (var character in value)
        {
            if (character is Separator or ' ' or '\t')
            {
                continue;
            }

            builder.Append(character is >= 'a' and <= 'z' ? (char)(character - ('a' - 'A')) : character);
        }

        return builder.ToString();
    }

    public static bool IsWellFormed(string? normalized) =>
        normalized is { Length: Length } && !normalized.AsSpan().ContainsAnyExcept(AlphabetValues);

    public static string Format(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        var builder = new StringBuilder(code.Length + (code.Length / GroupLength));

        for (var index = 0; index < code.Length; index++)
        {
            if (index > 0 && index % GroupLength == 0)
            {
                builder.Append(Separator);
            }

            builder.Append(code[index]);
        }

        return builder.ToString();
    }
}
