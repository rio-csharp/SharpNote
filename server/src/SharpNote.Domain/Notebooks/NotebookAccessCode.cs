using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Notebooks;

public sealed class NotebookAccessCode : Entity
{
    public const int CodeHashLength = 64;

    private NotebookAccessCode() : base(Guid.Empty)
    {
    }

    private NotebookAccessCode(Guid id, Guid notebookId, string codeHash, bool enabled, DateTimeOffset createdAtUtc)
        : base(id)
    {
        NotebookId = notebookId;
        CodeHash = codeHash;
        Enabled = enabled;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public string CodeHash { get; private set; } = string.Empty;

    public bool Enabled { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static NotebookAccessCode Issue(Guid notebookId, string codeHash, DateTimeOffset createdAtUtc)
    {
        if (notebookId == Guid.Empty)
        {
            throw new ArgumentException("The notebook of an access code is required.", nameof(notebookId));
        }

        return new NotebookAccessCode(Guid.CreateVersion7(), notebookId, ValidateHash(codeHash), enabled: true, createdAtUtc);
    }

    public void Rotate(string codeHash, DateTimeOffset rotatedAtUtc)
    {
        CodeHash = ValidateHash(codeHash);
        Enabled = true;
        UpdatedAtUtc = rotatedAtUtc;
    }

    public void Disable(DateTimeOffset disabledAtUtc)
    {
        Enabled = false;
        UpdatedAtUtc = disabledAtUtc;
    }

    public void Enable(DateTimeOffset enabledAtUtc)
    {
        Enabled = true;
        UpdatedAtUtc = enabledAtUtc;
    }

    private static string ValidateHash(string codeHash)
    {
        if (codeHash is not { Length: CodeHashLength })
        {
            throw new ArgumentException($"An access code hash must be {CodeHashLength} characters long.", nameof(codeHash));
        }

        return codeHash;
    }
}
