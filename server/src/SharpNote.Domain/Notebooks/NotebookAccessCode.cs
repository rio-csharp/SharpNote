using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Notebooks;

public sealed class NotebookAccessCode : Entity
{
    private NotebookAccessCode() : base(Guid.Empty)
    {
    }

    private NotebookAccessCode(Guid id, Guid notebookId, AccessCode code, bool enabled, DateTimeOffset createdAtUtc)
        : base(id)
    {
        NotebookId = notebookId;
        Code = code;
        Enabled = enabled;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid NotebookId { get; private set; }

    public AccessCode Code { get; private set; } = null!;

    public bool Enabled { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static NotebookAccessCode Issue(Guid notebookId, AccessCode code, DateTimeOffset createdAtUtc)
    {
        if (notebookId == Guid.Empty)
        {
            throw new ArgumentException("The notebook of an access code is required.", nameof(notebookId));
        }

        return new NotebookAccessCode(Guid.CreateVersion7(), notebookId, code, enabled: true, createdAtUtc);
    }

    public void Rotate(AccessCode code, DateTimeOffset rotatedAtUtc)
    {
        Code = code;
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

}
