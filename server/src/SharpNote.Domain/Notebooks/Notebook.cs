using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Notebooks;

public sealed class Notebook : Entity
{
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 2000;

    private Notebook()
        : base(Guid.Empty) { }

    private Notebook(
        Guid id,
        Guid ownerId,
        string slug,
        string title,
        string? description,
        NotebookVisibility visibility,
        DateTimeOffset createdAtUtc
    )
        : base(id)
    {
        OwnerId = ownerId;
        Slug = slug;
        Title = title;
        Description = description;
        Visibility = visibility;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid OwnerId { get; private set; }

    public string Slug { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public NotebookVisibility Visibility { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? TrashedAtUtc { get; private set; }

    public bool IsTrashed => TrashedAtUtc is not null;

    public bool IsPubliclyReadable => !IsTrashed && Visibility == NotebookVisibility.Public;

    public bool SupportsAccessCode => Visibility == NotebookVisibility.Private;

    public static Notebook Create(
        Guid ownerId,
        string title,
        string? description,
        string slug,
        DateTimeOffset createdAtUtc,
        NotebookVisibility visibility = NotebookVisibility.Private
    )
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("The owner of a notebook is required.", nameof(ownerId));
        }

        if (!Enum.IsDefined(visibility))
        {
            throw new ArgumentOutOfRangeException(nameof(visibility));
        }

        return new Notebook(
            Guid.CreateVersion7(),
            ownerId,
            ValidateSlug(slug),
            ValidateTitle(title),
            NormalizeDescription(description),
            visibility,
            createdAtUtc
        );
    }

    public void UpdateMetadata(string title, string? description, DateTimeOffset updatedAtUtc)
    {
        EnsureNotTrashed();

        var validatedTitle = ValidateTitle(title);
        var normalizedDescription = NormalizeDescription(description);
        if (validatedTitle == Title && normalizedDescription == Description)
        {
            return;
        }

        Title = validatedTitle;
        Description = normalizedDescription;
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
        UpdatedAtUtc = updatedAtUtc;
    }

    public void MoveToTrash(DateTimeOffset trashedAtUtc)
    {
        if (IsTrashed)
        {
            return;
        }

        Visibility = NotebookVisibility.Private;
        TrashedAtUtc = trashedAtUtc;
        UpdatedAtUtc = trashedAtUtc;
    }

    public void Restore(DateTimeOffset restoredAtUtc)
    {
        if (!IsTrashed)
        {
            return;
        }

        TrashedAtUtc = null;
        UpdatedAtUtc = restoredAtUtc;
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
