namespace SharpNote.Domain.Notebooks;

public sealed class NotebookAccessCode
{
    private NotebookAccessCode() { }

    private NotebookAccessCode(Guid notebookId, string protectedCode, DateTimeOffset createdAtUtc)
    {
        NotebookId = notebookId;
        ProtectedCode = protectedCode;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public string ProtectedCode { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static NotebookAccessCode Issue(Guid notebookId, string protectedCode, DateTimeOffset createdAtUtc)
    {
        if (notebookId == Guid.Empty)
        {
            throw new ArgumentException("The notebook of an access code is required.", nameof(notebookId));
        }

        return new NotebookAccessCode(notebookId, ValidateProtectedCode(protectedCode), createdAtUtc);
    }

    public void Rotate(string protectedCode, DateTimeOffset rotatedAtUtc)
    {
        ProtectedCode = ValidateProtectedCode(protectedCode);
        if (rotatedAtUtc > UpdatedAtUtc)
        {
            UpdatedAtUtc = rotatedAtUtc;
        }
    }

    private static string ValidateProtectedCode(string protectedCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedCode);
        return protectedCode;
    }
}
