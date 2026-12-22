using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Abstractions;

public interface IAccessTokenGenerator
{
    AccessToken Generate(User user, Guid sessionId);
}
