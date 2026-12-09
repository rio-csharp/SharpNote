using SharpNote.Domain.Identity;
using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Notebooks;

public sealed class NotebookShare : Entity
{
    public const int MaxRecipientIdentifierLength = User.MaxEmailLength;

    private NotebookShare()
        : base(Guid.Empty)
    {
        RecipientIdentifier = string.Empty;
    }

    private NotebookShare(
        Guid id,
        Guid notebookId,
        string recipientIdentifier,
        Guid? recipientId,
        NotebookRole role,
        DateTimeOffset grantedAtUtc
    )
        : base(id)
    {
        NotebookId = notebookId;
        RecipientIdentifier = recipientIdentifier;
        RecipientId = recipientId;
        Role = role;
        GrantedAtUtc = grantedAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public string RecipientIdentifier { get; private set; }

    public Guid? RecipientId { get; private set; }

    public NotebookRole Role { get; private set; }

    public DateTimeOffset GrantedAtUtc { get; private set; }

    public bool IsPending => RecipientId is null;

    public static NotebookShare Create(
        Guid notebookId,
        string recipientIdentifier,
        Guid? recipientId,
        NotebookRole role,
        DateTimeOffset grantedAtUtc
    )
    {
        if (notebookId == Guid.Empty)
        {
            throw new ArgumentException("The notebook of a share is required.", nameof(notebookId));
        }

        if (string.IsNullOrWhiteSpace(recipientIdentifier))
        {
            throw new ArgumentException(
                $"The recipient of a share is required and cannot exceed {MaxRecipientIdentifierLength} characters.",
                nameof(recipientIdentifier)
            );
        }

        var normalizedIdentifier = recipientIdentifier.Trim().ToLowerInvariant();
        if (normalizedIdentifier.Length > MaxRecipientIdentifierLength)
        {
            throw new ArgumentException(
                $"The recipient of a share is required and cannot exceed {MaxRecipientIdentifierLength} characters.",
                nameof(recipientIdentifier)
            );
        }

        if (recipientId == Guid.Empty)
        {
            throw new ArgumentException("The recipient account of a share cannot be empty.", nameof(recipientId));
        }

        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "The role is not supported.");
        }

        return new NotebookShare(Guid.CreateVersion7(), notebookId, normalizedIdentifier, recipientId, role, grantedAtUtc);
    }

    public void Claim(Guid recipientId)
    {
        if (recipientId == Guid.Empty)
        {
            throw new ArgumentException("The recipient account of a share cannot be empty.", nameof(recipientId));
        }

        if (RecipientId is not null)
        {
            throw new InvalidOperationException("The share already belongs to an account.");
        }

        RecipientId = recipientId;
    }

    public void ChangeRole(NotebookRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "The role is not supported.");
        }

        Role = role;
    }

    public void MergeRole(NotebookRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "The role is not supported.");
        }

        if (role > Role)
        {
            Role = role;
        }
    }
}
