using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.RefreshSession;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Auth;

public class RefreshTokenCommandHandlerTests
{
    private static readonly Guid FamilyId = Guid.CreateVersion7();

    private readonly FakeUserRepository _users = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeAccessTokenGenerator _accessTokens = new();
    private readonly FakeRefreshTokenService _refreshTokens = new();
    private readonly User _user = User.Create("tom", "tom@example.com", "Tom", "hashed:Passw0rd!", DateTimeOffset.UnixEpoch);

    public RefreshTokenCommandHandlerTests() => _users.Seed(_user);

    [Fact]
    public async Task A_live_token_is_exchanged_for_a_new_session()
    {
        _refreshTokens.ConsumeResult = new RefreshTokenConsumption(_user.Id, FamilyId);

        var result = await Handle("refresh-1");

        Assert.True(result.IsSuccess);
        Assert.Equal("token-for-tom", result.Value!.AccessToken);
        Assert.Equal("refresh-1", result.Value.RefreshToken);
        Assert.Single(_refreshTokens.IssuedFor);
        Assert.Equal<Guid?>([FamilyId], _refreshTokens.IssuedFamilies);
        Assert.Equal(1, _unitOfWork.SaveChangesCount);
        Assert.True(_unitOfWork.Transactions.Single().Committed);
    }

    [Fact]
    public async Task An_unknown_token_is_rejected_without_issuing_anything()
    {
        var result = await Handle("not-a-token");

        Assert.Equal(AuthErrors.InvalidRefreshToken, result.Error);
        Assert.Empty(_refreshTokens.IssuedFor);
        Assert.Equal(0, _unitOfWork.SaveChangesCount);
        Assert.False(_unitOfWork.Transactions.Single().Committed);
    }

    [Fact]
    public async Task A_replay_that_revoked_the_family_is_still_committed()
    {
        _refreshTokens.ConsumeResult = new RefreshTokenConsumption(null, FamilyRevoked: true);

        var result = await Handle("replayed-token");

        Assert.Equal(AuthErrors.InvalidRefreshToken, result.Error);
        Assert.Empty(_refreshTokens.IssuedFor);
        Assert.Equal(1, _unitOfWork.SaveChangesCount);
        Assert.True(_unitOfWork.Transactions.Single().Committed);
    }

    private Task<Result<AuthSessionResponse>> Handle(string token) =>
        new RefreshTokenCommandHandler(_users, _unitOfWork, _refreshTokens, new AuthSessionIssuer(_accessTokens, _refreshTokens)).Handle(
            new RefreshTokenCommand(token),
            CancellationToken.None
        );
}
