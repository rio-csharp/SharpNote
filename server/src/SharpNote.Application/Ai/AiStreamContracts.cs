using SharpNote.Domain.Ai;

namespace SharpNote.Application.Ai;

public sealed record AiStreamEvent(string Type, object? Data = null);

public sealed class AiChatException(string message) : Exception(message);

public sealed record PreparedAiStream(Guid UserId, Guid NotebookId, AiSession? Session, IReadOnlyList<AiMessage> ExistingMessages);

public sealed record ValidatedAiStreamRequest(Guid NotebookId, Guid? SessionId, Guid? PageId, string Content, AiPermissionMode Mode);
