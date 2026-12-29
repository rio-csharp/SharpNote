namespace SharpNote.Application.Ai;

public sealed record AiSessionSummaryResponse(
    Guid Id,
    Guid NotebookId,
    string Title,
    bool IsCompacted,
    Guid? CompactedFromSessionId,
    int LastInputTokens,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc
);

public sealed record AiMessageResponse(
    Guid Id,
    int Sequence,
    string Role,
    string Kind,
    string Content,
    string? ReasoningContent,
    Guid? PageId,
    IReadOnlyList<string> ToolNames,
    DateTimeOffset CreatedAtUtc
);

public sealed record AiSessionDetailResponse(
    Guid Id,
    Guid NotebookId,
    string Title,
    bool IsCompacted,
    Guid? CompactedFromSessionId,
    int LastInputTokens,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<AiMessageResponse> Messages
);
