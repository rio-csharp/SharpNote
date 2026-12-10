using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Pages;

public sealed class Page : Entity, ISortable
{
    public const int MaxTitleLength = 200;
    public const int MaxSortKeyLength = 64;
    public const int MaxDepth = 10;

    private Page()
        : base(Guid.Empty) { }

    private Page(
        Guid id,
        Guid notebookId,
        Guid? parentId,
        PageKind kind,
        string title,
        string slug,
        string sortKey,
        DateTimeOffset createdAtUtc
    )
        : base(id)
    {
        NotebookId = notebookId;
        ParentId = parentId;
        Kind = kind;
        Title = title;
        Slug = slug;
        SortKey = sortKey;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public Guid? ParentId { get; private set; }

    public PageKind Kind { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Slug { get; private set; } = string.Empty;

    public string SortKey { get; private set; } = string.Empty;

    public bool IsArchived { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? TrashedAtUtc { get; private set; }

    public Guid? TrashedRootId { get; private set; }

    public bool IsTrashed => TrashedAtUtc is not null;

    public bool IsTrashRoot => IsTrashed && TrashedRootId == Id;

    public bool CanHaveContent => Kind == PageKind.Document;

    public static Page Create(
        Guid notebookId,
        Guid? parentId,
        PageKind kind,
        string title,
        string slug,
        string sortKey,
        DateTimeOffset createdAtUtc
    )
    {
        if (notebookId == Guid.Empty)
        {
            throw new ArgumentException("The notebook of a page is required.", nameof(notebookId));
        }

        if (parentId == Guid.Empty)
        {
            throw new ArgumentException("A parent page id cannot be empty.", nameof(parentId));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        return new Page(
            Guid.CreateVersion7(),
            notebookId,
            parentId,
            kind,
            ValidateTitle(title),
            ValidateSlug(slug),
            ValidateSortKey(sortKey),
            createdAtUtc
        );
    }

    public void Update(string title, bool isArchived, DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();

        var validatedTitle = ValidateTitle(title);
        if (validatedTitle == Title && isArchived == IsArchived)
        {
            return;
        }

        Title = validatedTitle;
        IsArchived = isArchived;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void ChangeSlug(string slug, DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();

        var validatedSlug = ValidateSlug(slug);
        if (validatedSlug == Slug)
        {
            return;
        }

        Slug = validatedSlug;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void MoveTo(Guid? parentId, string sortKey, DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();

        if (parentId == Guid.Empty)
        {
            throw new ArgumentException("A parent page id cannot be empty.", nameof(parentId));
        }

        if (parentId == Id)
        {
            throw new InvalidOperationException("A page cannot be its own parent.");
        }

        var validatedSortKey = ValidateSortKey(sortKey);
        if (parentId == ParentId && validatedSortKey == SortKey)
        {
            return;
        }

        ParentId = parentId;
        SortKey = validatedSortKey;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void Rekey(string sortKey) => SortKey = ValidateSortKey(sortKey);

    public void Touch(DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();
        UpdatedAtUtc = updatedAtUtc;
    }

    public void MoveToTrash(Guid trashedRootId, DateTimeOffset trashedAtUtc)
    {
        if (trashedRootId == Guid.Empty)
        {
            throw new ArgumentException("A trash root id is required.", nameof(trashedRootId));
        }

        if (IsTrashed)
        {
            return;
        }

        TrashedAtUtc = trashedAtUtc;
        TrashedRootId = trashedRootId;
        UpdatedAtUtc = trashedAtUtc;
    }

    public void Restore(DateTimeOffset restoredAtUtc)
    {
        if (!IsTrashed)
        {
            return;
        }

        TrashedAtUtc = null;
        TrashedRootId = null;
        UpdatedAtUtc = restoredAtUtc;
    }

    public void Restore(string sortKey, DateTimeOffset restoredAtUtc)
    {
        if (!IsTrashed)
        {
            return;
        }

        SortKey = ValidateSortKey(sortKey);
        TrashedAtUtc = null;
        TrashedRootId = null;
        UpdatedAtUtc = restoredAtUtc;
    }

    public void RestoreToRoot(string sortKey, DateTimeOffset restoredAtUtc)
    {
        if (!IsTrashed)
        {
            return;
        }

        ParentId = null;
        SortKey = ValidateSortKey(sortKey);
        TrashedAtUtc = null;
        TrashedRootId = null;
        UpdatedAtUtc = restoredAtUtc;
    }

    private void EnsureNotTrashed()
    {
        if (IsTrashed)
        {
            throw new InvalidOperationException("A trashed page cannot be modified.");
        }
    }

    private static string ValidateTitle(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var normalizedTitle = title.Trim();
        if (normalizedTitle.Length > MaxTitleLength)
        {
            throw new ArgumentException($"A page title cannot exceed {MaxTitleLength} characters.", nameof(title));
        }

        return normalizedTitle;
    }

    private static string ValidateSlug(string slug)
    {
        if (!PageSlug.IsValid(slug))
        {
            throw new ArgumentException(
                $"A page slug must be at most {PageSlug.MaxLength} lowercase letters, digits and single dashes.",
                nameof(slug)
            );
        }

        return slug;
    }

    private static string ValidateSortKey(string sortKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sortKey);

        if (sortKey.Length > MaxSortKeyLength)
        {
            throw new ArgumentException($"A page sort key cannot exceed {MaxSortKeyLength} characters.", nameof(sortKey));
        }

        return sortKey;
    }
}
