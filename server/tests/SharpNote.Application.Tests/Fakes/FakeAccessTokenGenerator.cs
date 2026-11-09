using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeAccessTokenGenerator : IAccessTokenGenerator
{
    public List<User> GeneratedFor { get; } = [];

    public AccessToken Generate(User user)
    {
        GeneratedFor.Add(user);

        return new AccessToken($"token-for-{user.UserName}", DateTimeOffset.UnixEpoch);
    }
}
