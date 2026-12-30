using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Domain.Ai;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class AiSessionRepository(SharpNoteDbContext dbContext) : IAiSessionRepository, IAsyncDisposable
{
    private readonly HashSet<string> heldLocks = [];

    public async Task<bool> TryLockForRequestAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        var key = $"ai-session:{userId:N}:{sessionId:N}";
        if (heldLocks.Contains(key))
            return false;

        // Pin the connection, not a transaction, across model calls and independent tool commits.
        var first = heldLocks.Count == 0;
        if (first)
            await dbContext.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            var acquired = await dbContext
                .Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock(hashtextextended({key}, 0)) AS \"Value\"")
                .SingleAsync(cancellationToken);
            if (acquired)
                heldLocks.Add(key);
            return acquired;
        }
        finally
        {
            if (first && heldLocks.Count == 0)
                await dbContext.Database.CloseConnectionAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (heldLocks.Count == 0)
            return;

        try
        {
            foreach (var key in heldLocks)
                await dbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock(hashtextextended({key}, 0))");
        }
        finally
        {
            heldLocks.Clear();
            await dbContext.Database.CloseConnectionAsync();
        }
    }

    public async Task<IReadOnlyList<Guid>> ListContinuationIdsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await dbContext.AiSessions.Where(s => s.CompactedFromSessionId == sessionId).Select(s => s.Id).ToArrayAsync(cancellationToken);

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
