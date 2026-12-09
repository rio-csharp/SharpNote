using System.Buffers;
using System.Text;

namespace SharpNote.Domain.Notebooks;

public static class NotebookAccessCodeFormat
{
    public const int Length = 16;
    public const int GroupLength = 4;
    public const char Separator = '-';
    public const int FormattedLength = Length + (Length / GroupLength) - 1;

    // Crockford's base32 alphabet leaves out I, L, O and U, so a code survives being read aloud and typed back.
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private static readonly SearchValues<char> AlphabetValues = SearchValues.Create(Alphabet);

    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Length);

        foreach (var character in value.Trim().ToUpperInvariant())
        {
            switch (character)
            {
                case Separator or ' ' or '\t':
                    continue;
                case 'I' or 'L':
                    builder.Append('1');
                    break;
                case 'O':
                    builder.Append('0');
                    break;
                default:
                    builder.Append(character);
                    break;
            }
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
