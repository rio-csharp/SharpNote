using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Logout;
using SharpNote.Application.Common;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Application.Vault;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Auth;

public class LogoutCommandHandlerTests
{
    private readonly FakeSessionService _sessions = new();

    [Fact]
    public async Task Logout_revokes_the_presented_first_party_token()
    {
        var result = await Handle("refresh-1");

        Assert.True(result.IsSuccess);
        Assert.Equal([("refresh-1", SessionType.FirstParty)], _sessions.RevokedByToken);
    }

    [Fact]
    public async Task Logout_of_an_unknown_token_still_succeeds()
    {
        var result = await Handle("unknown");

        Assert.True(result.IsSuccess);
        Assert.Equal([("unknown", SessionType.FirstParty)], _sessions.RevokedByToken);
    }

    private Task<Result> Handle(string token) =>
        new LogoutCommandHandler(_sessions, new NullCurrentUserAccessor(), new NullVaultSessionStore()).Handle(
            new LogoutCommand(token),
            CancellationToken.None
        );

    private sealed class NullCurrentUserAccessor : ICurrentUserAccessor
    {
        public Guid? UserId => null;
    }

    private sealed class NullVaultSessionStore : IUserVaultSessionStore
    {
        public void SetKey(Guid userId, byte[] key, TimeSpan ttl) { }

        public byte[]? TryGetKey(Guid userId) => null;

        public void Clear(Guid userId) { }
    }
}
