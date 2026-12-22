using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;

public sealed record CreatePersonalAccessTokenRequest(
    string Name,
    PersonalAccessTokenScope Scope = PersonalAccessTokenScope.Read,
    DateTimeOffset? ExpiresAtUtc = null
);
