using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Notebooks;

public sealed class NotebookShare : Entity
{
    private NotebookShare() : base(Guid.Empty)
    {
    }

    private NotebookShare(Guid id, Guid notebookId, Guid recipientId, NotebookRole role, DateTimeOffset grantedAtUtc)
        : base(id)
    {
        NotebookId = notebookId;
        RecipientId = recipientId;
        Role = role;
        GrantedAtUtc = grantedAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public Guid RecipientId { get; private set; }

    public NotebookRole Role { get; private set; }

    public DateTimeOffset GrantedAtUtc { get; private set; }

    public static NotebookShare Create(Guid notebookId, Guid recipientId, NotebookRole role, DateTimeOffset grantedAtUtc)
    {
        if (notebookId == Guid.Empty)
        {
            throw new ArgumentException("The notebook of a share is required.", nameof(notebookId));
        }

        if (recipientId == Guid.Empty)
        {
            throw new ArgumentException("The recipient of a share is required.", nameof(recipientId));
        }

        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "The role is not supported.");
        }

        return new NotebookShare(Guid.CreateVersion7(), notebookId, recipientId, role, grantedAtUtc);
    }

    public void ChangeRole(NotebookRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "The role is not supported.");
        }

        Role = role;
    }
}
