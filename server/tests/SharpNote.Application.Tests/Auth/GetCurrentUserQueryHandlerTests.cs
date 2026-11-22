using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Profile;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Auth;

public class GetCurrentUserQueryHandlerTests
{
    private readonly FakeUserRepository _users = new();

    [Fact]
    public async Task Existing_user_is_projected_to_a_profile()
    {
        var user = User.Create("tom", "tom@example.com", "Tom", "hashed:Passw0rd!", DateTimeOffset.UnixEpoch);
        _users.Seed(user);

        var result = await new GetCurrentUserQueryHandler(_users)
            .Handle(new GetCurrentUserQuery(user.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(user.Id, result.Value!.Id);
        Assert.Equal("tom", result.Value.UserName);
        Assert.Equal("Tom", result.Value.DisplayName);
    }

    [Fact]
    public async Task Unknown_user_is_not_found()
    {
        var result = await new GetCurrentUserQueryHandler(_users)
            .Handle(new GetCurrentUserQuery(Guid.CreateVersion7()), CancellationToken.None);

        Assert.Equal(AuthErrors.UserNotFound, result.Error);
    }
}
