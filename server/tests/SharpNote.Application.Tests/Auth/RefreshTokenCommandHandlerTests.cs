using SharpNote.Application.Auth;
using SharpNote.Application.Auth.RefreshSession;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Sessions;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Auth;

public class RefreshTokenCommandHandlerTests
{
    private static readonly Guid SessionId = Guid.CreateVersion7();

    private readonly FakeUserRepository _users = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeAccessTokenGenerator _accessTokens = new();
    private readonly FakeSessionService _sessions = new();
    private readonly FakeRefreshTokenPolicy _policy = new();
    private readonly User _user = User.Create("tom", "tom@example.com", "Tom", "hashed:Passw0rd!", DateTimeOffset.UnixEpoch);

    public RefreshTokenCommandHandlerTests() => _users.Seed(_user);

    [Fact]
    public async Task A_live_token_is_exchanged_for_a_new_token_with_same_session_id()
    {
        _sessions.RotateResult = new SessionRotationResult(
            SessionRotationStatus.Rotated,
            SessionId,
            _user.Id,
            new IssuedRefreshToken("refresh-2", DateTimeOffset.UnixEpoch.AddDays(30))
        );

        var result = await Handle("refresh-1");

        Assert.True(result.IsSuccess);
        Assert.Equal(SessionId, result.Value!.SessionId);
        Assert.Equal("token-for-tom", result.Value.AccessToken);
        Assert.Equal("refresh-2", result.Value.RefreshToken);
        Assert.Equal(SessionId, _accessTokens.GeneratedFor.Single().SessionId);
        Assert.Equal(1, _unitOfWork.SaveChangesCount);
        Assert.True(_unitOfWork.Transactions.Single().Committed);
    }

    [Fact]
    public async Task An_unknown_token_is_rejected_without_issuing_anything()
    {
        var result = await Handle("not-a-token");

        Assert.Equal(AuthErrors.InvalidRefreshToken, result.Error);
        Assert.Empty(_accessTokens.GeneratedFor);
        Assert.Equal(0, _unitOfWork.SaveChangesCount);
        Assert.False(_unitOfWork.Transactions.Single().Committed);
    }

    [Fact]
    public async Task A_replay_that_revoked_the_session_is_still_committed()
    {
        _sessions.RotateResult = new SessionRotationResult(SessionRotationStatus.ReusedRevoked);

        var result = await Handle("replayed-token");

        Assert.Equal(AuthErrors.InvalidRefreshToken, result.Error);
        Assert.Empty(_accessTokens.GeneratedFor);
        Assert.Equal(0, _unitOfWork.SaveChangesCount);
        Assert.True(_unitOfWork.Transactions.Single().Committed);
    }

    private Task<Result<AuthSessionResponse>> Handle(string token) =>
        new RefreshTokenCommandHandler(_users, _unitOfWork, _sessions, _policy, _accessTokens).Handle(
            new RefreshTokenCommand(token),
            CancellationToken.None
        );
}
