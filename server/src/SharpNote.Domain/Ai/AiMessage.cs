using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Ai;

public static class AiMessageRoles
{
    public const string User = "user";
    public const string Assistant = "assistant";
    public const string Tool = "tool";
}

public static class AiMessageKinds
{
    public const string Message = "message";
    public const string Compaction = "compaction";
}

public sealed class AiMessage : Entity
{
    private AiMessage()
        : base(Guid.Empty) { }

    private AiMessage(
        Guid id,
        Guid sessionId,
        int sequence,
        string role,
        string kind,
        string content,
        string? contextPreamble,
        Guid? pageId,
        string? toolCallsJson,
        string? toolCallId,
        string? toolName,
        string? reasoningContent,
        string? reasoningProtectedData,
        DateTimeOffset createdAtUtc
    )
        : base(id)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("AI message session ID is required.", nameof(sessionId));
        }

        if (sequence <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), "AI message sequence must be positive.");
        }

        SessionId = sessionId;
        Sequence = sequence;
        Role = role;
        Kind = kind;
        Content = content;
        ContextPreamble = contextPreamble;
        PageId = pageId;
        ToolCallsJson = toolCallsJson;
        ToolCallId = toolCallId;
        ToolName = toolName;
        ReasoningContent = reasoningContent;
        ReasoningProtectedData = reasoningProtectedData;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid SessionId { get; private set; }

    public int Sequence { get; private set; }

    public string Role { get; private set; } = string.Empty;

    public string Kind { get; private set; } = AiMessageKinds.Message;

    public string Content { get; private set; } = string.Empty;

    public string? ContextPreamble { get; private set; }

    public Guid? PageId { get; private set; }

    public string? ToolCallsJson { get; private set; }

    public string? ToolCallId { get; private set; }

    public string? ToolName { get; private set; }

    public string? ReasoningContent { get; private set; }

    public string? ReasoningProtectedData { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static AiMessage CreateUser(
        Guid sessionId,
        int sequence,
        string content,
        string? contextPreamble,
        Guid? pageId,
        DateTimeOffset createdAtUtc
    ) =>
        new(
            Guid.CreateVersion7(),
            sessionId,
            sequence,
            AiMessageRoles.User,
            AiMessageKinds.Message,
            content,
            contextPreamble,
            pageId,
            null,
            null,
            null,
            null,
            null,
            createdAtUtc
        );

    public static AiMessage CreateCompaction(
        Guid sessionId,
        int sequence,
        string summary,
        string contextPreamble,
        DateTimeOffset createdAtUtc
    ) =>
        new(
            Guid.CreateVersion7(),
            sessionId,
            sequence,
            AiMessageRoles.User,
            AiMessageKinds.Compaction,
            summary,
            contextPreamble,
            null,
            null,
            null,
            null,
            null,
            null,
            createdAtUtc
        );

    public static AiMessage CreateAssistant(
        Guid sessionId,
        int sequence,
        string content,
        string? toolCallsJson,
        DateTimeOffset createdAtUtc,
        string? reasoningContent = null,
        string? reasoningProtectedData = null
    ) =>
        new(
            Guid.CreateVersion7(),
            sessionId,
            sequence,
            AiMessageRoles.Assistant,
            AiMessageKinds.Message,
            content,
            null,
            null,
            toolCallsJson,
            null,
            null,
            reasoningContent,
            reasoningProtectedData,
            createdAtUtc
        );

    public static AiMessage CreateTool(
        Guid sessionId,
        int sequence,
        string toolCallId,
        string toolName,
        string content,
        DateTimeOffset createdAtUtc
    ) =>
        new(
            Guid.CreateVersion7(),
            sessionId,
            sequence,
            AiMessageRoles.Tool,
            AiMessageKinds.Message,
            content,
            null,
            null,
            null,
            toolCallId,
            toolName,
            null,
            null,
            createdAtUtc
        );
}
