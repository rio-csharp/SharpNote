using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Domain.Ai;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class AiSessionRepository(SharpNoteDbContext dbContext) : IAiSessionRepository
{
    public Task<AiSession?> FindByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        dbContext.AiSessions.FirstOrDefaultAsync(session => session.Id == sessionId, cancellationToken);

    public async Task<IReadOnlyList<AiSession>> ListByNotebookAsync(Guid userId, Guid notebookId, CancellationToken cancellationToken) =>
        await dbContext
            .AiSessions.AsNoTracking()
            .Where(session => session.UserId == userId && session.NotebookId == notebookId)
            .OrderByDescending(session => session.UpdatedAtUtc)
            .Take(50)
            .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<AiMessage>> ListMessagesAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await dbContext
            .AiMessages.AsNoTracking()
            .Where(message => message.SessionId == sessionId)
            .OrderBy(message => message.Sequence)
            .ToArrayAsync(cancellationToken);

    public void AddSession(AiSession session) => dbContext.AiSessions.Add(session);

    public void RemoveSession(AiSession session) => dbContext.AiSessions.Remove(session);

    public void AddMessage(AiMessage message) => dbContext.AiMessages.Add(message);
}
