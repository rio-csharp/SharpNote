using SharpNote.Application.Ai;

namespace SharpNote.Host.Ai;

public sealed record AiChatRequest(IReadOnlyList<AiInputMessage> Messages, Guid? PageId = null, string? Mode = null);
