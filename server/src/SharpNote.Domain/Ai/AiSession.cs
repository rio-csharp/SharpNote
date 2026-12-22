using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Ai;

public sealed class AiSession : Entity
{
    public const int MaxTitleLength = 120;

    private AiSession()
        : base(Guid.Empty) { }

    private AiSession(Guid id, Guid userId, Guid notebookId, string title, Guid? compactedFromSessionId, DateTimeOffset createdAtUtc)
        : base(id)
    {
        UserId = userId;
        NotebookId = notebookId;
        Title = title;
        CompactedFromSessionId = compactedFromSessionId;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid UserId { get; private set; }

    public Guid NotebookId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public Guid? CompactedFromSessionId { get; private set; }

    public DateTimeOffset? CompactedAtUtc { get; private set; }

    public bool IsCompacted => CompactedAtUtc is not null;

    public int LastInputTokens { get; private set; }

    public bool HasReportedContext { get; private set; }

    public Guid? LastReportedPageId { get; private set; }

    public string? LastReportedMode { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static AiSession Create(
        Guid userId,
        Guid notebookId,
        string title,
        DateTimeOffset createdAtUtc,
        Guid? compactedFromSessionId = null
    )
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID is required.", nameof(userId));
        if (notebookId == Guid.Empty)
            throw new ArgumentException("Notebook ID is required.", nameof(notebookId));

        return new AiSession(Guid.CreateVersion7(), userId, notebookId, NormalizeTitle(title), compactedFromSessionId, createdAtUtc);
    }

    public void RecordContext(Guid? pageId, string mode, DateTimeOffset nowUtc)
    {
        HasReportedContext = true;
        LastReportedPageId = pageId;
        LastReportedMode = mode;
        UpdatedAtUtc = nowUtc;
    }

    public void RecordTokenUsage(int inputTokens, DateTimeOffset nowUtc)
    {
        if (inputTokens > 0)
            LastInputTokens = inputTokens;
        UpdatedAtUtc = nowUtc;
    }

    public void MarkCompacted(DateTimeOffset nowUtc)
    {
        if (CompactedAtUtc is not null)
            return;

        CompactedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void Rename(string title, DateTimeOffset nowUtc)
    {
        var trimmed = (title ?? string.Empty).Trim().ReplaceLineEndings(" ");
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ArgumentException("Session title cannot be empty.", nameof(title));
        }

        if (trimmed.Length > MaxTitleLength)
        {
            throw new ArgumentException($"Session title cannot exceed {MaxTitleLength} characters.", nameof(title));
        }

        Title = trimmed;
        UpdatedAtUtc = nowUtc;
    }

    public static string NormalizeTitle(string? title)
    {
        var trimmed = (title ?? string.Empty).Trim().ReplaceLineEndings(" ");
        if (string.IsNullOrEmpty(trimmed))
            return "New chat";
        if (trimmed.Length <= MaxTitleLength)
            return trimmed;

        var cut = MaxTitleLength;
        if (char.IsHighSurrogate(trimmed[cut - 1]))
            cut--;
        return trimmed[..cut].TrimEnd();
    }
}
