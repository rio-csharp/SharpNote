using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Blocks;

public sealed class Block : Entity, ISortable
{
    public const int MaxSortKeyLength = 64;
    public const int MaxDepth = 10;
    public const int MaxContentJsonLength = 65_536;
    public const int MaxBlocksPerPage = 5_000;
    public const int MaxTypeLength = 32;

    public static IComparer<Block> OrderComparer { get; } = Comparer<Block>.Create(CompareOrder);

    public static int CompareOrder(Block? left, Block? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        var sortKeyOrder = string.CompareOrdinal(left.SortKey, right.SortKey);
        return sortKeyOrder != 0 ? sortKeyOrder : left.Id.CompareTo(right.Id);
    }

    private Block()
        : base(Guid.Empty) { }

    private Block(Guid id, Guid pageId, Guid? parentBlockId, string type, string contentJson, string plainText, string sortKey)
        : base(id)
    {
        PageId = pageId;
        ParentBlockId = parentBlockId;
        Type = type;
        ContentJson = contentJson;
        PlainText = plainText;
        SortKey = sortKey;
        Version = 1;
    }

    public Guid PageId { get; private set; }

    public Guid? ParentBlockId { get; private set; }

    public string Type { get; private set; } = string.Empty;

    public string ContentJson { get; private set; } = string.Empty;

    public string PlainText { get; private set; } = string.Empty;

    public string SortKey { get; private set; } = string.Empty;

    public long Version { get; private set; }

    public static Block Create(
        Guid pageId,
        Guid? parentBlockId,
        string type,
        string contentJson,
        string plainText,
        string sortKey,
        Guid? id = null
    )
    {
        if (pageId == Guid.Empty)
        {
            throw new ArgumentException("The page of a block is required.", nameof(pageId));
        }

        if (parentBlockId == Guid.Empty)
        {
            throw new ArgumentException("A parent block id cannot be empty.", nameof(parentBlockId));
        }

        if (id == Guid.Empty)
        {
            throw new ArgumentException("A block id cannot be empty.", nameof(id));
        }

        return new Block(
            id ?? Guid.CreateVersion7(),
            pageId,
            parentBlockId,
            ValidateType(type),
            ValidateContentJson(contentJson),
            ValidatePlainText(plainText),
            ValidateSortKey(sortKey)
        );
    }

    public bool Update(string type, string contentJson, string plainText)
    {
        var validatedType = ValidateType(type);
        var validatedContentJson = ValidateContentJson(contentJson);
        var validatedPlainText = ValidatePlainText(plainText);

        if (
            string.Equals(Type, validatedType, StringComparison.Ordinal)
            && string.Equals(ContentJson, validatedContentJson, StringComparison.Ordinal)
            && string.Equals(PlainText, validatedPlainText, StringComparison.Ordinal)
        )
        {
            return false;
        }

        Type = validatedType;
        ContentJson = validatedContentJson;
        PlainText = validatedPlainText;
        Version++;
        return true;
    }

    public bool MoveTo(Guid? parentBlockId, string sortKey)
    {
        if (parentBlockId == Guid.Empty)
        {
            throw new ArgumentException("A parent block id cannot be empty.", nameof(parentBlockId));
        }

        if (parentBlockId == Id)
        {
            throw new InvalidOperationException("A block cannot be its own parent.");
        }

        var validatedSortKey = ValidateSortKey(sortKey);
        if (parentBlockId == ParentBlockId && string.Equals(validatedSortKey, SortKey, StringComparison.Ordinal))
        {
            return false;
        }

        ParentBlockId = parentBlockId;
        SortKey = validatedSortKey;
        Version++;
        return true;
    }

    public void Rekey(string sortKey) => SortKey = ValidateSortKey(sortKey);

    private static string ValidateType(string type)
    {
        if (!BlockTypes.IsKnown(type))
        {
            throw new ArgumentException($"Unknown block type '{type}'.", nameof(type));
        }

        return type;
    }

    private static string ValidateContentJson(string contentJson)
    {
        ArgumentNullException.ThrowIfNull(contentJson);

        if (contentJson.Length > MaxContentJsonLength)
        {
            throw new ArgumentException($"Block content cannot exceed {MaxContentJsonLength} characters.", nameof(contentJson));
        }

        return contentJson;
    }

    private static string ValidatePlainText(string plainText)
    {
        ArgumentNullException.ThrowIfNull(plainText);
        return plainText;
    }

    private static string ValidateSortKey(string sortKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sortKey);

        if (sortKey.Length > MaxSortKeyLength)
        {
            throw new ArgumentException($"A block sort key cannot exceed {MaxSortKeyLength} characters.", nameof(sortKey));
        }

        return sortKey;
    }
}
