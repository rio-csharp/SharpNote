using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Profile;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Auth;

public class GetCurrentUserQueryHandlerTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakeCurrentUserAccessor _currentUser = new();

    [Fact]
    public async Task Existing_user_is_projected_to_a_profile()
    {
        var user = User.Create("tom", "tom@example.com", "Tom", "hashed:Passw0rd!", DateTimeOffset.UnixEpoch);
        _users.Seed(user);
        _currentUser.UserId = user.Id;

        var result = await Handle();

        Assert.True(result.IsSuccess);
        Assert.Equal(user.Id, result.Value!.Id);
        Assert.Equal("tom", result.Value.UserName);
        Assert.Equal("Tom", result.Value.DisplayName);
    }

    [Fact]
    public async Task Unknown_user_is_not_found()
    {
        _currentUser.UserId = Guid.CreateVersion7();

        var result = await Handle();

        Assert.Equal(AuthErrors.UserNotFound, result.Error);
    }

    [Fact]
    public async Task A_caller_without_a_subject_is_unauthorized()
    {
        var result = await Handle();

        Assert.Equal(AuthErrors.InvalidToken, result.Error);
    }

    private Task<Result<UserProfileResponse>> Handle() =>
        new GetCurrentUserQueryHandler(new CurrentUserService(_currentUser, _users)).Handle(
            new GetCurrentUserQuery(),
            CancellationToken.None
        );
}
