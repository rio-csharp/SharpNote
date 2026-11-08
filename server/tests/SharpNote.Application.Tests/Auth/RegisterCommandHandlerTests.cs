using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Register;
using SharpNote.Application.Common;
using SharpNote.Application.Tests.Fakes;

namespace SharpNote.Application.Tests.Auth;

public class RegisterCommandHandlerTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakePasswordHasher _passwordHasher = new();

    [Fact]
    public async Task Valid_command_creates_the_user_and_returns_it()
    {
        var result = await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("tom", result.Value!.UserName);
        Assert.Equal("tom@example.com", result.Value.Email);
        Assert.Single(_users.Users);
        Assert.True(_users.Saved);
    }

    [Fact]
    public async Task Password_is_hashed_before_it_reaches_the_entity()
    {
        await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.Equal("hashed:Passw0rd!", _users.Users[0].PasswordHash);
    }

    [Fact]
    public async Task Email_is_trimmed_and_lowercased_before_it_is_stored()
    {
        await Handle("  Tom@Example.COM  ", "tom", "Passw0rd!", "Tom");

        Assert.Equal("tom@example.com", _users.Users[0].Email);
    }

    [Fact]
    public async Task User_name_is_trimmed_and_lowercased_before_it_is_stored()
    {
        await Handle("tom@example.com", "  Tom  ", "Passw0rd!", "Tom");

        Assert.Equal("tom", _users.Users[0].UserName);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected_with_a_conflict()
    {
        await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");
        _users.Saved = false;

        var result = await Handle("TOM@example.com", "tommy", "Passw0rd!", "Tommy");

        Assert.Equal(AuthErrors.EmailAlreadyRegistered, result.Error);
        Assert.Single(_users.Users);
        Assert.False(_users.Saved);
    }

    [Fact]
    public async Task Duplicate_user_name_is_rejected_with_a_conflict()
    {
        await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");
        _users.Saved = false;

        var result = await Handle("other@example.com", "TOM", "Passw0rd!", "Other");

        Assert.Equal(AuthErrors.UserNameTaken, result.Error);
        Assert.Single(_users.Users);
        Assert.False(_users.Saved);
    }

    [Fact]
    public async Task Email_conflict_reported_by_the_database_is_returned_as_a_conflict()
    {
        _users.SaveResult = UserSaveResult.EmailConflict;

        var result = await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.Equal(AuthErrors.EmailAlreadyRegistered, result.Error);
        Assert.Single(_users.Users);
    }

    [Fact]
    public async Task User_name_conflict_reported_by_the_database_is_returned_as_a_conflict()
    {
        _users.SaveResult = UserSaveResult.UserNameConflict;

        var result = await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.Equal(AuthErrors.UserNameTaken, result.Error);
        Assert.Single(_users.Users);
    }

    private Task<Result<RegisterResponse>> Handle(
        string email,
        string userName,
        string password,
        string displayName)
        => new RegisterCommandHandler(_users, _passwordHasher)
            .Handle(new RegisterCommand(email, userName, password, displayName), CancellationToken.None);
}
