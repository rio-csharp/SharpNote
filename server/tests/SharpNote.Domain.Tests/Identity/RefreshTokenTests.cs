using SharpNote.Domain.Identity;

namespace SharpNote.Domain.Tests.Identity;

public class RefreshTokenTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(100);

    [Fact]
    public void Create_sets_the_expected_values()
    {
        var expiresAt = Now.AddDays(30);
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, expiresAt);

        Assert.Equal("hash", token.TokenHash);
        Assert.Equal(Now, token.CreatedAtUtc);
        Assert.Equal(expiresAt, token.ExpiresAtUtc);
        Assert.Null(token.RevokedAtUtc);
        Assert.Equal(7, token.Id.Version);
    }

    [Fact]
    public void Create_rejects_an_empty_owner()
        => Assert.Throws<ArgumentException>(
            () => RefreshToken.Create(Guid.Empty, "hash", Now, Now.AddDays(1)));

    [Fact]
    public void Create_rejects_a_blank_hash()
        => Assert.Throws<ArgumentException>(
            () => RefreshToken.Create(Guid.CreateVersion7(), " ", Now, Now.AddDays(1)));

    [Fact]
    public void Create_rejects_an_expiry_that_is_not_after_creation()
        => Assert.Throws<ArgumentException>(
            () => RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now));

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

        token.Revoke(Now.AddHours(1));

        Assert.False(token.IsActive(Now.AddHours(2)));
        Assert.Equal(Now.AddHours(1), token.RevokedAtUtc);
    }

    [Fact]
    public void Revoke_keeps_the_first_revocation_time()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now.AddDays(1));

        token.Revoke(Now.AddHours(1));
        token.Revoke(Now.AddHours(2));

        Assert.Equal(Now.AddHours(1), token.RevokedAtUtc);
    }

    [Fact]
    public void A_token_that_is_both_revoked_and_expired_is_not_active()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now.AddDays(1));

        token.Revoke(Now.AddHours(1));

        Assert.False(token.IsActive(Now.AddDays(2)));
    }
}
