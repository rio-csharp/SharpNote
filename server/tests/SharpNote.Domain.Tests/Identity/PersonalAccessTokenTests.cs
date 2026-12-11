using SharpNote.Domain.Identity;

namespace SharpNote.Domain.Tests.Identity;

public sealed class PersonalAccessTokenTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidArguments_SetsPropertiesAndIsActive()
    {
        var userId = Guid.CreateVersion7();
        var expiresAt = CreatedAt.AddDays(30);

        var token = PersonalAccessToken.Create(
            userId,
            "  Claude Code  ",
            "sn_pat_AbCdEfGh",
            new string('A', 64),
            PersonalAccessTokenScope.Write,
            CreatedAt,
            expiresAt
        );

        Assert.NotEqual(Guid.Empty, token.Id);
        Assert.Equal(userId, token.UserId);
        Assert.Equal("Claude Code", token.Name);
        Assert.Equal("sn_pat_AbCdEfGh", token.TokenPrefix);
        Assert.Equal(PersonalAccessTokenScope.Write, token.Scope);
        Assert.Equal(CreatedAt, token.CreatedAtUtc);
        Assert.Equal(expiresAt, token.ExpiresAtUtc);
        Assert.Null(token.LastUsedAtUtc);
        Assert.Null(token.RevokedAtUtc);
        Assert.True(token.IsActive(CreatedAt));
        Assert.True(token.IsActive(expiresAt.AddSeconds(-1)));
        Assert.False(token.IsActive(expiresAt));
    }

    [Fact]
    public void Create_WithoutExpiration_RemainsActiveIndefinitely()
    {
        var token = PersonalAccessToken.Create(
            Guid.CreateVersion7(),
            "Cursor",
            "sn_pat_12345678",
            new string('B', 64),
            PersonalAccessTokenScope.Read,
            CreatedAt,
            null
        );

        Assert.Null(token.ExpiresAtUtc);
        Assert.True(token.IsActive(CreatedAt.AddYears(10)));
    }

    [Fact]
    public void Create_WithInvalidArguments_Throws()
    {
        var userId = Guid.CreateVersion7();
        var hash = new string('A', 64);

        Assert.Throws<ArgumentException>(() =>
            PersonalAccessToken.Create(Guid.Empty, "Test", "sn_pat_12345678", hash, PersonalAccessTokenScope.Read, CreatedAt, null)
        );

        Assert.Throws<ArgumentException>(() =>
            PersonalAccessToken.Create(userId, "   ", "sn_pat_12345678", hash, PersonalAccessTokenScope.Read, CreatedAt, null)
        );

        Assert.Throws<ArgumentException>(() =>
            PersonalAccessToken.Create(
                userId,
                new string('x', PersonalAccessToken.MaxNameLength + 1),
                "sn_pat_12345678",
                hash,
                PersonalAccessTokenScope.Read,
                CreatedAt,
                null
            )
        );

        Assert.Throws<ArgumentException>(() =>
            PersonalAccessToken.Create(userId, "Test", "sn_pat_12345678", hash, PersonalAccessTokenScope.Read, CreatedAt, CreatedAt)
        );

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PersonalAccessToken.Create(userId, "Test", "sn_pat_12345678", hash, (PersonalAccessTokenScope)999, CreatedAt, null)
        );
    }

    [Fact]
    public void Revoke_DeactivatesTokenAndIsIdempotent()
    {
        var token = PersonalAccessToken.Create(
            Guid.CreateVersion7(),
            "Cursor",
            "sn_pat_12345678",
            new string('C', 64),
            PersonalAccessTokenScope.Read,
            CreatedAt,
            null
        );

        var firstRevoke = CreatedAt.AddHours(1);
        var secondRevoke = CreatedAt.AddHours(2);

        token.Revoke(firstRevoke);
        token.Revoke(secondRevoke);

        Assert.Equal(firstRevoke, token.RevokedAtUtc);
        Assert.False(token.IsActive(firstRevoke));
    }

    [Fact]
    public void MarkUsed_AdvancesLastUsedTimestampMonotonically()
    {
        var token = PersonalAccessToken.Create(
            Guid.CreateVersion7(),
            "Cursor",
            "sn_pat_12345678",
            new string('D', 64),
            PersonalAccessTokenScope.Read,
            CreatedAt,
            null
        );

        var t1 = CreatedAt.AddMinutes(5);
        var t2 = CreatedAt.AddMinutes(10);

        token.MarkUsed(t2);
        token.MarkUsed(t1);

        Assert.Equal(t2, token.LastUsedAtUtc);
    }

    [Fact]
    public void ScopeGrants_FollowsHierarchy()
    {
        Assert.True(PersonalAccessTokenScope.Read.Grants(PersonalAccessTokenScope.Read));
        Assert.False(PersonalAccessTokenScope.Read.Grants(PersonalAccessTokenScope.Write));
        Assert.True(PersonalAccessTokenScope.Write.Grants(PersonalAccessTokenScope.Read));
        Assert.True(PersonalAccessTokenScope.Write.Grants(PersonalAccessTokenScope.Write));
        Assert.True(PersonalAccessTokenScope.Manage.Grants(PersonalAccessTokenScope.Read));
        Assert.True(PersonalAccessTokenScope.Manage.Grants(PersonalAccessTokenScope.Write));
        Assert.True(PersonalAccessTokenScope.Manage.Grants(PersonalAccessTokenScope.Manage));
        Assert.False(PersonalAccessTokenScope.Write.Grants(PersonalAccessTokenScope.Manage));
    }
}
