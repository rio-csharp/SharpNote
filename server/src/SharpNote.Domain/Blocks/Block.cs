using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Blocks;

public sealed class Block : Entity, ISortable
{
    public const int MaxSortKeyLength = 64;
    public const int MaxDepth = 10;
    public const int MaxContentJsonLength = 65_536;
    public const int MaxBlocksPerPage = 5_000;
    public const int MaxTypeLength = 32;

    private Block()
        : base(Guid.Empty) { }

    private Block(
        Guid id,
        Guid pageId,
        Guid? parentBlockId,
        string type,
        string contentJson,
        string plainText,
        string sortKey,
        DateTimeOffset createdAtUtc
    )
        : base(id)
    {
        PageId = pageId;
        ParentBlockId = parentBlockId;
        Type = type;
        ContentJson = contentJson;
        PlainText = plainText;
        SortKey = sortKey;
        Version = 1;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid PageId { get; private set; }

    public Guid? ParentBlockId { get; private set; }

    public string Type { get; private set; } = string.Empty;

    public string ContentJson { get; private set; } = string.Empty;

    public string PlainText { get; private set; } = string.Empty;

    public string SortKey { get; private set; } = string.Empty;

    public long Version { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static Block Create(
        Guid pageId,
        Guid? parentBlockId,
        string type,
        string contentJson,
        string plainText,
        string sortKey,
        DateTimeOffset createdAtUtc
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

        return new Block(
            Guid.CreateVersion7(),
            pageId,
            parentBlockId,
            ValidateType(type),
            ValidateContentJson(contentJson),
            ValidatePlainText(plainText),
            ValidateSortKey(sortKey),
            createdAtUtc
        );
    }

    public void Update(string type, string contentJson, string plainText, DateTimeOffset updatedAtUtc)
    {
        var validatedType = ValidateType(type);
        var validatedContentJson = ValidateContentJson(contentJson);
        var validatedPlainText = ValidatePlainText(plainText);

        Type = validatedType;
        ContentJson = validatedContentJson;
        PlainText = validatedPlainText;
        Version++;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void MoveTo(Guid? parentBlockId, string sortKey, DateTimeOffset updatedAtUtc)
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
        if (parentBlockId == ParentBlockId && validatedSortKey == SortKey)
        {
            return;
        }

        ParentBlockId = parentBlockId;
        SortKey = validatedSortKey;
        Version++;
        UpdatedAtUtc = updatedAtUtc;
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
