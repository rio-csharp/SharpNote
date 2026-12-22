using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeAccessTokenGenerator : IAccessTokenGenerator
{
    public List<(User User, Guid SessionId)> GeneratedFor { get; } = [];

    public AccessToken Generate(User user, Guid sessionId)
    {
        GeneratedFor.Add((user, sessionId));

        return new AccessToken($"token-for-{user.UserName}", DateTimeOffset.UnixEpoch);
    }
}
