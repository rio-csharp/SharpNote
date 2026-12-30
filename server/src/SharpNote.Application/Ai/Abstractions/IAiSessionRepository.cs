using SharpNote.Domain.Ai;

namespace SharpNote.Application.Ai.Abstractions;

public interface IAiSessionRepository
{
    Task<bool> TryLockForRequestAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListContinuationIdsAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<AiSession?> FindByIdAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AiSession>> ListByNotebookAsync(Guid userId, Guid notebookId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AiMessage>> ListMessagesAsync(Guid sessionId, CancellationToken cancellationToken);

    void AddSession(AiSession session);

    void RemoveSession(AiSession session);

    void AddMessage(AiMessage message);
}
