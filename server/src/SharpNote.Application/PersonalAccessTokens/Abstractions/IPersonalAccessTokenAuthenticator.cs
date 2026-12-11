using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens.Abstractions;

public sealed record AuthenticatedPersonalAccessToken(Guid TokenId, Guid UserId, PersonalAccessTokenScope Scope);

public interface IPersonalAccessTokenAuthenticator
{
    Task<AuthenticatedPersonalAccessToken?> AuthenticateAsync(string plaintextToken, CancellationToken cancellationToken);
}
