using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Notebooks;

public sealed class NotebookAccessCode : Entity
{
    public const int MaxProtectedCodeLength = 128;

    private NotebookAccessCode()
        : base(Guid.Empty) { }

    private NotebookAccessCode(Guid id, Guid notebookId, string protectedCode, bool enabled, DateTimeOffset createdAtUtc)
        : base(id)
    {
        NotebookId = notebookId;
        ProtectedCode = protectedCode;
        Enabled = enabled;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public string ProtectedCode { get; private set; } = string.Empty;

    public bool Enabled { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static NotebookAccessCode Issue(Guid notebookId, string protectedCode, DateTimeOffset createdAtUtc)
    {
        if (notebookId == Guid.Empty)
        {
            throw new ArgumentException("The notebook of an access code is required.", nameof(notebookId));
        }

        return new NotebookAccessCode(Guid.CreateVersion7(), notebookId, ValidateProtectedCode(protectedCode), enabled: true, createdAtUtc);
    }

    public void Rotate(string protectedCode, DateTimeOffset rotatedAtUtc)
    {
        ProtectedCode = ValidateProtectedCode(protectedCode);
        Enabled = true;
        UpdatedAtUtc = rotatedAtUtc;
    }

    private static string ValidateProtectedCode(string protectedCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedCode);

        if (protectedCode.Length > MaxProtectedCodeLength)
        {
            throw new ArgumentException(
                $"The protected access code cannot exceed {MaxProtectedCodeLength} characters.",
                nameof(protectedCode)
            );
        }

        return protectedCode;
    }
}
