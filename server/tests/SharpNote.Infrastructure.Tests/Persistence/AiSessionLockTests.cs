using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Tests.Persistence;

public sealed class AiSessionLockTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    [Fact]
    public async Task Session_lock_excludes_other_connections_until_request_disposal()
    {
        database.SkipIfUnavailable();
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        await using var other = new AiSessionRepository(second);
        await using (var owner = new AiSessionRepository(first))
        {
            Assert.True(await owner.TryLockForRequestAsync(userId, sessionId, default));
            Assert.False(await other.TryLockForRequestAsync(userId, sessionId, default));
            Assert.True(await other.TryLockForRequestAsync(userId, Guid.NewGuid(), default));
            Assert.True(await other.TryLockForRequestAsync(Guid.NewGuid(), sessionId, default));
            Assert.Null(first.Database.CurrentTransaction);
        }

        Assert.True(await other.TryLockForRequestAsync(userId, sessionId, default));
    }
}
