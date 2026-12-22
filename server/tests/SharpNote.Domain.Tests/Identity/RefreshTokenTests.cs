using SharpNote.Domain.Identity;

namespace SharpNote.Domain.Tests.Identity;

public class RefreshTokenTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(100);

    [Fact]
    public void Create_sets_the_expected_values()
    {
        var sessionId = Guid.CreateVersion7();
        var expiresAt = Now.AddDays(30);
        var token = RefreshToken.Create(sessionId, "hash", Now, expiresAt);

        Assert.Equal(sessionId, token.SessionId);
        Assert.Equal("hash", token.TokenHash);
        Assert.Equal(Now, token.CreatedAtUtc);
        Assert.Equal(expiresAt, token.ExpiresAtUtc);
        Assert.Null(token.RevokedAtUtc);
        Assert.Equal(7, token.Id.Version);
        Assert.NotEqual(sessionId, token.Id);
    }

    [Fact]
    public void Create_rejects_an_empty_session() =>
        Assert.Throws<ArgumentException>(() => RefreshToken.Create(Guid.Empty, "hash", Now, Now.AddDays(1)));

    [Fact]
    public void Create_rejects_a_blank_hash() =>
        Assert.Throws<ArgumentException>(() => RefreshToken.Create(Guid.CreateVersion7(), " ", Now, Now.AddDays(1)));

    [Fact]
    public void Create_rejects_an_expiry_that_is_not_after_creation() =>
        Assert.Throws<ArgumentException>(() => RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now));

    [Fact]
    public void A_fresh_token_is_active()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now.AddDays(1));

        Assert.True(token.IsActive(Now));
        Assert.True(token.IsActive(Now.AddDays(1).AddTicks(-1)));
    }

    [Fact]
    public void An_expired_token_is_not_active()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now.AddDays(1));

        Assert.False(token.IsActive(Now.AddDays(1)));
    }

    [Fact]
    public void A_revoked_token_is_not_active()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now.AddDays(1));

        token.Revoke(Now.AddHours(1), RefreshTokenRevocationReason.Logout);

        Assert.False(token.IsActive(Now.AddHours(2)));
        Assert.Equal(Now.AddHours(1), token.RevokedAtUtc);
        Assert.Equal(RefreshTokenRevocationReason.Logout, token.RevokedReason);
    }

    [Fact]
    public void Revoke_keeps_the_first_revocation_time_and_reason()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now.AddDays(1));

        token.Revoke(Now.AddHours(1), RefreshTokenRevocationReason.Rotated);
        token.Revoke(Now.AddHours(2), RefreshTokenRevocationReason.Compromised);

        Assert.Equal(Now.AddHours(1), token.RevokedAtUtc);
        Assert.Equal(RefreshTokenRevocationReason.Rotated, token.RevokedReason);
    }

    [Fact]
    public void UserSession_tracks_refresh_and_revocation()
    {
        var userId = Guid.CreateVersion7();
        var session = UserSession.Create(userId, SessionType.FirstParty, Now, Now.AddDays(30));

        Assert.Equal(userId, session.UserId);
        Assert.Equal(SessionType.FirstParty, session.Type);
        Assert.Null(session.LastRefreshedAtUtc);
        Assert.True(session.IsActive(Now));

        var refreshedAt = Now.AddDays(20);
        session.RecordRefresh(refreshedAt, refreshedAt.AddDays(30));
        Assert.Equal(refreshedAt, session.LastRefreshedAtUtc);
        Assert.Equal(refreshedAt.AddDays(30), session.ExpiresAtUtc);
        Assert.True(session.IsActive(Now.AddDays(40)));

        session.Revoke(Now.AddDays(21), SessionRevocationReason.Logout);
        session.Revoke(Now.AddDays(22), SessionRevocationReason.Compromised);
        Assert.False(session.IsActive(Now.AddDays(21)));
        Assert.Equal(SessionRevocationReason.Logout, session.RevokedReason);
    }
}
