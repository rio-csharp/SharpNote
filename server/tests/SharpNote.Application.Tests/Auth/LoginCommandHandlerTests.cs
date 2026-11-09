using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Login;
using SharpNote.Application.Common;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Auth;

public class LoginCommandHandlerTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakePasswordHasher _passwordHasher = new();
    private readonly FakeAccessTokenGenerator _accessTokens = new();

    public LoginCommandHandlerTests()
    {
        _users.Add(User.Create("tom", "tom@example.com", "Tom", _passwordHasher.Hash("Passw0rd!")));
    }

    [Fact]
    public async Task Email_and_password_return_an_access_token()
    {
        var result = await Handle("tom@example.com", "Passw0rd!");

        Assert.True(result.IsSuccess);
        Assert.Equal("token-for-tom", result.Value!.AccessToken);
        Assert.Single(_accessTokens.GeneratedFor);
    }

    [Fact]
    public async Task User_name_and_password_return_an_access_token()
    {
        var result = await Handle("tom", "Passw0rd!");

        Assert.True(result.IsSuccess);
        Assert.Single(_accessTokens.GeneratedFor);
    }

    [Theory]
    [InlineData("  TOM@Example.COM  ")]
    [InlineData("  TOM  ")]
    public async Task Identifier_ignores_surrounding_whitespace_and_case(string identifier)
    {
        var result = await Handle(identifier, "Passw0rd!");

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("tom@example.com", "wrong")]
    [InlineData("tom", "wrong")]
    [InlineData("jerry@example.com", "Passw0rd!")]
    public async Task Invalid_credentials_are_rejected_without_issuing_a_token(string identifier, string password)
    {
        var result = await Handle(identifier, password);

        Assert.Equal(AuthErrors.InvalidCredentials, result.Error);
        Assert.Empty(_accessTokens.GeneratedFor);
    }

    private Task<Result<LoginResponse>> Handle(string identifier, string password)
        => new LoginCommandHandler(_users, _passwordHasher, _accessTokens)
            .Handle(new LoginCommand(identifier, password), CancellationToken.None);
}
