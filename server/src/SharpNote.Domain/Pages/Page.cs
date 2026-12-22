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
        string title,
        string? icon,
        string slug,
        string sortKey,
        DateTimeOffset createdAtUtc
    )
        : base(id)
    {
        NotebookId = notebookId;
        ParentId = parentId;
        Title = title;
        Icon = icon;
        Slug = slug;
        SortKey = sortKey;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public Guid? ParentId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string? Icon { get; private set; }

    public string Slug { get; private set; } = string.Empty;

    public string SortKey { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? TrashedAtUtc { get; private set; }

    public Guid? TrashedRootId { get; private set; }

    public bool IsTrashed => TrashedAtUtc is not null;

    public bool IsTrashRoot => IsTrashed && TrashedRootId == Id;

    public static string NormalizeTitle(string? title) => title?.Trim() ?? string.Empty;

    public static Page Create(
        Guid notebookId,
        Guid? parentId,
        string title,
        string? icon,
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

        return new Page(
            Guid.CreateVersion7(),
            notebookId,
            parentId,
            ValidateTitle(title),
            ValidateIcon(icon),
            ValidateSlug(slug),
            ValidateSortKey(sortKey),
            createdAtUtc
        );
    }

    public void ChangeTitle(string title, DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();

        var validatedTitle = ValidateTitle(title);
        if (validatedTitle == Title)
        {
            return;
        }

        Title = validatedTitle;
        AdvanceUpdatedAt(updatedAtUtc);
    }

    public void ChangeIcon(string? icon, DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();

        var validatedIcon = ValidateIcon(icon);
        if (validatedIcon == Icon)
        {
            return;
        }

        Icon = validatedIcon;
        AdvanceUpdatedAt(updatedAtUtc);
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
        AdvanceUpdatedAt(updatedAtUtc);
    }

    public void MoveTo(Guid? parentId, string sortKey)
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
    }

    public void Rekey(string sortKey) => SortKey = ValidateSortKey(sortKey);

    public void MarkContentChanged(DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();
        AdvanceUpdatedAt(updatedAtUtc);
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

        if (trashedRootId == Id)
        {
            ParentId = null;
        }

        TrashedAtUtc = trashedAtUtc;
        TrashedRootId = trashedRootId;
    }

    public void RestoreRoot(string sortKey)
    {
        if (!IsTrashed)
        {
            return;
        }

        ParentId = null;
        SortKey = ValidateSortKey(sortKey);
        TrashedAtUtc = null;
        TrashedRootId = null;
    }

    public void RestoreMember()
    {
        if (!IsTrashed)
        {
            return;
        }

        TrashedAtUtc = null;
        TrashedRootId = null;
    }

    private void AdvanceUpdatedAt(DateTimeOffset updatedAtUtc)
    {
        if (updatedAtUtc > UpdatedAtUtc)
        {
            UpdatedAtUtc = updatedAtUtc;
        }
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

        var normalizedTitle = NormalizeTitle(title);
        if (normalizedTitle.Length > MaxTitleLength)
        {
            throw new ArgumentException($"A page title cannot exceed {MaxTitleLength} characters.", nameof(title));
        }

        return normalizedTitle;
    }

    private static string? ValidateIcon(string? icon)
    {
        var normalized = EmojiIcon.Normalize(icon);
        if (normalized is not null && !EmojiIcon.IsValid(normalized))
        {
            throw new ArgumentException("A page icon must be a single emoji.", nameof(icon));
        }

        return normalized;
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
