namespace SharpNote.Host.Controllers;

public sealed record AiChatRequest(Guid NotebookId, string Content, Guid? SessionId = null, Guid? PageId = null, string? Mode = null);

public sealed record AiRenameSessionRequest(string Title);
