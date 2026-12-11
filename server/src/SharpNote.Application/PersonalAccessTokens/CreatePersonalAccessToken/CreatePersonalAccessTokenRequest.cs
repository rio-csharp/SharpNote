using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;

public sealed record CreatePersonalAccessTokenRequest(
    string Name,
    PersonalAccessTokenScope Scope = PersonalAccessTokenScope.Write,
    DateTimeOffset? ExpiresAtUtc = null
);
