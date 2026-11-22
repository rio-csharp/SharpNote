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
    public void Create_starts_a_new_family_of_its_own()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now.AddDays(1));

        Assert.NotEqual(Guid.Empty, token.FamilyId);
        Assert.NotEqual(token.Id, token.FamilyId);
    }

    [Fact]
    public void CreateInFamily_keeps_the_family_but_not_the_token_id()
    {
        var familyId = Guid.CreateVersion7();
        var token = RefreshToken.CreateInFamily(Guid.CreateVersion7(), familyId, "hash", Now, Now.AddDays(1));

        Assert.Equal(familyId, token.FamilyId);
        Assert.NotEqual(familyId, token.Id);
    }

    [Fact]
    public void CreateInFamily_rejects_an_empty_family()
        => Assert.Throws<ArgumentException>(
            () => RefreshToken.CreateInFamily(Guid.CreateVersion7(), Guid.Empty, "hash", Now, Now.AddDays(1)));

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

        token.Revoke(Now.AddHours(1), RefreshTokenRevocationReason.LoggedOut);

        Assert.False(token.IsActive(Now.AddHours(2)));
        Assert.Equal(Now.AddHours(1), token.RevokedAtUtc);
        Assert.Equal(RefreshTokenRevocationReason.LoggedOut, token.RevokedReason);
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
    public void A_token_that_is_both_revoked_and_expired_is_not_active()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", Now, Now.AddDays(1));

        token.Revoke(Now.AddHours(1), RefreshTokenRevocationReason.LoggedOut);

        Assert.False(token.IsActive(Now.AddDays(2)));
    }
}
