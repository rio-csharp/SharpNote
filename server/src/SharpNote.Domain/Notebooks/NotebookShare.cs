namespace SharpNote.Domain.Notebooks;

public sealed class NotebookShare
{
    private NotebookShare() { }

    private NotebookShare(Guid notebookId, Guid recipientId, DateTimeOffset grantedAtUtc)
    {
        NotebookId = notebookId;
        RecipientId = recipientId;
        GrantedAtUtc = grantedAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public Guid RecipientId { get; private set; }

    public DateTimeOffset GrantedAtUtc { get; private set; }

    public static NotebookShare Create(Guid notebookId, Guid recipientId, DateTimeOffset grantedAtUtc)
    {
        if (notebookId == Guid.Empty)
        {
            throw new ArgumentException("The notebook of a share is required.", nameof(notebookId));
        }

        if (recipientId == Guid.Empty)
        {
            throw new ArgumentException("The recipient account of a share is required.", nameof(recipientId));
        }

        return new NotebookShare(notebookId, recipientId, grantedAtUtc);
    }
}
