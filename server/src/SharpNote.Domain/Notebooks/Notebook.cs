using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Notebooks;

public sealed class Notebook : Entity
{
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 2000;

    private Notebook()
        : base(Guid.Empty) { }

    private Notebook(Guid id, Guid ownerId, string slug, string title, string? description, string? icon, DateTimeOffset createdAtUtc)
        : base(id)
    {
        OwnerId = ownerId;
        Slug = slug;
        Title = title;
        Description = description;
        Icon = icon;
        Visibility = NotebookVisibility.Private;
        IsPinned = false;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid OwnerId { get; private set; }

    public string Slug { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public string? Icon { get; private set; }

    public NotebookVisibility Visibility { get; private set; }

    public bool IsPinned { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? TrashedAtUtc { get; private set; }

    public bool IsTrashed => TrashedAtUtc is not null;

    public bool IsPubliclyReadable => !IsTrashed && Visibility == NotebookVisibility.Public;

    public bool SupportsAccessCode => !IsTrashed && Visibility == NotebookVisibility.Private;

    public static Notebook Create(Guid ownerId, string title, string? description, string? icon, string slug, DateTimeOffset createdAtUtc)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("The owner of a notebook is required.", nameof(ownerId));
        }

        return new Notebook(
            Guid.CreateVersion7(),
            ownerId,
            ValidateSlug(slug),
            ValidateTitle(title),
            NormalizeDescription(description),
            ValidateIcon(icon),
            createdAtUtc
        );
    }

    public void UpdateMetadata(string title, string? description, string? icon, DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();

        var validatedTitle = ValidateTitle(title);
        var normalizedDescription = NormalizeDescription(description);
        var validatedIcon = ValidateIcon(icon);
        if (validatedTitle == Title && normalizedDescription == Description && validatedIcon == Icon)
        {
            return;
        }

        Title = validatedTitle;
        Description = normalizedDescription;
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

    public void ChangeVisibility(NotebookVisibility visibility, DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();

        if (!Enum.IsDefined(visibility))
        {
            throw new ArgumentOutOfRangeException(nameof(visibility), visibility, "The visibility is not supported.");
        }

        if (visibility == Visibility)
        {
            return;
        }

        Visibility = visibility;
        AdvanceUpdatedAt(updatedAtUtc);
    }

    public void SetPinned(bool isPinned)
    {
        EnsureNotTrashed();
        IsPinned = isPinned;
    }

    public void MoveToTrash(DateTimeOffset trashedAtUtc)
    {
        if (IsTrashed)
        {
            return;
        }

        Visibility = NotebookVisibility.Private;
        IsPinned = false;
        TrashedAtUtc = trashedAtUtc;
    }

    public void Restore()
    {
        if (!IsTrashed)
        {
            return;
        }

        TrashedAtUtc = null;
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
            throw new InvalidOperationException("A trashed notebook cannot be modified.");
        }
    }

    private static string ValidateTitle(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var normalizedTitle = title.Trim();
        if (normalizedTitle.Length > MaxTitleLength)
        {
            throw new ArgumentException($"A notebook title cannot exceed {MaxTitleLength} characters.", nameof(title));
        }

        return normalizedTitle;
    }

    private static string? NormalizeDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var normalizedDescription = description.Trim();
        if (normalizedDescription.Length > MaxDescriptionLength)
        {
            throw new ArgumentException($"A notebook description cannot exceed {MaxDescriptionLength} characters.", nameof(description));
        }

        return normalizedDescription;
    }

    private static string? ValidateIcon(string? icon)
    {
        var normalized = NotebookIcon.Normalize(icon);
        if (normalized is not null && !NotebookIcon.IsValid(normalized))
        {
            throw new ArgumentException("A notebook icon must be a single emoji.", nameof(icon));
        }

        return normalized;
    }

    private static string ValidateSlug(string slug)
    {
        if (!NotebookSlug.IsValid(slug))
        {
            throw new ArgumentException(
                $"A notebook slug must be at most {NotebookSlug.MaxLength} lowercase letters, digits and single dashes.",
                nameof(slug)
            );
        }

        return slug;
    }
}
