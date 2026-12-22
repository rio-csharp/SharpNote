using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Login;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Auth;

public class LoginCommandHandlerTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _passwordHasher = new();
    private readonly FakeAccessTokenGenerator _accessTokens = new();
    private readonly FakeSessionService _sessions = new();
    private readonly FakeRefreshTokenPolicy _policy = new();

    public LoginCommandHandlerTests()
    {
        _users.Seed(User.Create("tom", "tom@example.com", "Tom", _passwordHasher.Hash("Passw0rd!"), DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public async Task Email_and_password_return_a_session()
    {
        var expectedSessionId = Guid.CreateVersion7();
        _sessions.NextSessionId = expectedSessionId;

        var result = await Handle("tom@example.com", "Passw0rd!");

        Assert.True(result.IsSuccess);
        Assert.Equal("tom", result.Value!.User.UserName);
        Assert.Equal(expectedSessionId, result.Value.SessionId);
        Assert.Equal("token-for-tom", result.Value.AccessToken);
        Assert.Equal("refresh-1", result.Value.RefreshToken);
        Assert.Single(_accessTokens.GeneratedFor);
        Assert.Equal(expectedSessionId, _accessTokens.GeneratedFor[0].SessionId);
        Assert.Single(_sessions.StartedFor);
        Assert.Equal(SessionType.FirstParty, _sessions.StartedFor[0].Policy.Type);
        Assert.Equal(1, _unitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task User_name_and_password_return_a_session()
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
        Assert.Empty(_sessions.StartedFor);
        Assert.Equal(0, _unitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Legacy_password_hashes_are_rehashed_on_successful_login()
    {
        var user = User.Create("legacy", "legacy@example.com", "Legacy", "legacy:Passw0rd!", DateTimeOffset.UnixEpoch);
        _users.Seed(user);

        var result = await Handle("legacy", "Passw0rd!");

        Assert.True(result.IsSuccess);
        Assert.Equal("hashed:Passw0rd!", user.PasswordHash);
        Assert.Equal(1, _unitOfWork.SaveChangesCount);
    }

    private Task<Result<AuthSessionResponse>> Handle(string identifier, string password) =>
        new LoginCommandHandler(_users, _unitOfWork, _passwordHasher, new AuthSessionIssuer(_accessTokens, _sessions, _policy)).Handle(
            new LoginCommand(identifier, password),
            CancellationToken.None
        );
}
