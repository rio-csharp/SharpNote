using System.Text;

namespace SharpNote.Domain.Primitives;

public interface ISortable
{
    string SortKey { get; }

    void Rekey(string sortKey);
}

public static class SortKeys
{
    public const int RebalanceThreshold = 48;
    private const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyz";

    public static string First() => Between(null, null);

    public static string KeyForInsert<T>(IReadOnlyList<T> siblings, int insertIndex)
        where T : ISortable
    {
        var before = insertIndex > 0 ? siblings[insertIndex - 1].SortKey : null;
        var after = insertIndex < siblings.Count ? siblings[insertIndex].SortKey : null;
        var hasValidGap = before is null || after is null || string.CompareOrdinal(before, after) < 0;
        if (hasValidGap)
        {
            var key = Between(before, after);
            if (
                key.Length <= RebalanceThreshold
                && (before is null || string.CompareOrdinal(before, key) < 0)
                && (after is null || string.CompareOrdinal(key, after) < 0)
            )
            {
                return key;
            }
        }

        var keys = EvenlySpaced(siblings.Count + 1);
        for (var index = 0; index < siblings.Count; index++)
        {
            siblings[index].Rekey(keys[index < insertIndex ? index : index + 1]);
        }

        return keys[insertIndex];
    }

    public static IReadOnlyList<string> EvenlySpaced(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        var keys = new string[count];
        if (count == 0)
        {
            return keys;
        }

        var width = 1;
        long space = Alphabet.Length;
        while (space < count + 1)
        {
            width++;
            space *= Alphabet.Length;
        }

        var stride = Math.Max(1, space / (count + 1));
        for (var index = 0; index < count; index++)
        {
            keys[index] = ToBase36(stride * (index + 1), width);
        }

        return keys;
    }

    public static string Between(string? before, string? after)
    {
        if (before is not null && after is not null && string.CompareOrdinal(before, after) >= 0)
        {
            throw new ArgumentException("The lower bound must sort before the upper bound.");
        }

        var result = new StringBuilder();
        for (var position = 0; ; position++)
        {
            var low = before is not null && position < before.Length ? IndexOf(before[position]) : 0;
            var high = after is not null && position < after.Length ? IndexOf(after[position]) : Alphabet.Length;

            if (high - low <= 1)
            {
                result.Append(Alphabet[low]);
                continue;
            }

            result.Append(Alphabet[(low + high) / 2]);
            return result.ToString();
        }
    }

    private static int IndexOf(char ch)
    {
        var index = Alphabet.IndexOf(ch);
        if (index < 0)
        {
            throw new ArgumentException($"Invalid sort key character '{ch}'.");
        }

        return index;
    }

    private static string ToBase36(long value, int width)
    {
        var characters = new char[width];
        for (var position = width - 1; position >= 0; position--)
        {
            characters[position] = Alphabet[(int)(value % Alphabet.Length)];
            value /= Alphabet.Length;
        }

        return new string(characters);
    }
}
