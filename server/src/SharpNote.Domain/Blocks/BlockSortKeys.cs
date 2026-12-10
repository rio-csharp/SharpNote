using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Blocks;

public static class BlockSortKeys
{
    public const int RebalanceThreshold = 48;

    public static string KeyForInsert(IReadOnlyList<Block> siblings, int insertIndex)
    {
        var before = insertIndex > 0 ? siblings[insertIndex - 1].SortKey : null;
        var after = insertIndex < siblings.Count ? siblings[insertIndex].SortKey : null;
        var hasValidGap = before is null || after is null || string.CompareOrdinal(before, after) < 0;
        if (hasValidGap)
        {
            var key = SortKeys.Between(before, after);
            if (key.Length <= RebalanceThreshold)
            {
                return key;
            }
        }

        var keys = SortKeys.EvenlySpaced(siblings.Count + 1);
        for (var index = 0; index < siblings.Count; index++)
        {
            siblings[index].Rekey(keys[index < insertIndex ? index : index + 1]);
        }

        return keys[insertIndex];
    }
}
