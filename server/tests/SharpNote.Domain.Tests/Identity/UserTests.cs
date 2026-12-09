using SharpNote.Domain.Identity;

namespace SharpNote.Domain.Tests.Identity;

public class UserTests
{
    [Fact]
    public void Create_sets_the_expected_values()
    {
        var user = User.Create("tom", "tom@example.com", "Tom", "hash", DateTimeOffset.UnixEpoch);

        Assert.Equal("tom", user.UserName);
        Assert.Equal("tom@example.com", user.Email);
        Assert.Equal("Tom", user.DisplayName);
        Assert.Equal("hash", user.PasswordHash);
        Assert.Equal(DateTimeOffset.UnixEpoch, user.CreatedAtUtc);
    }

    [Fact]
    public void Create_generates_a_version_7_identifier()
    {
        var user = User.Create("tom", "tom@example.com", "Tom", "hash", DateTimeOffset.UnixEpoch);

        Assert.Equal(7, user.Id.Version);
    }

    [Theory]
    [InlineData("", "tom@example.com", "Tom", "hash")]
    [InlineData("tom", "  ", "Tom", "hash")]
    [InlineData("tom", "tom@example.com", "", "hash")]
    [InlineData("tom", "tom@example.com", "Tom", "")]
    [InlineData("tom@bad", "tom@example.com", "Tom", "hash")]
    public void Create_rejects_blank_or_invalid_arguments(string userName, string email, string displayName, string passwordHash)
    {
        Assert.Throws<ArgumentException>(() => User.Create(userName, email, displayName, passwordHash, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void Create_rejects_overlong_fields()
    {
        Assert.Throws<ArgumentException>(() =>
            User.Create(new string('a', User.MaxUserNameLength + 1), "tom@example.com", "Tom", "hash", DateTimeOffset.UnixEpoch)
        );
        Assert.Throws<ArgumentException>(() =>
            User.Create("tom", new string('a', User.MaxEmailLength + 1), "Tom", "hash", DateTimeOffset.UnixEpoch)
        );
        Assert.Throws<ArgumentException>(() =>
            User.Create("tom", "tom@example.com", new string('a', User.MaxDisplayNameLength + 1), "hash", DateTimeOffset.UnixEpoch)
        );
    }

    [Fact]
    public void ChangePasswordHash_replaces_the_stored_hash()
    {
        var user = User.Create("tom", "tom@example.com", "Tom", "hash", DateTimeOffset.UnixEpoch);

        user.ChangePasswordHash("new-hash");

        Assert.Equal("new-hash", user.PasswordHash);
    }
}
