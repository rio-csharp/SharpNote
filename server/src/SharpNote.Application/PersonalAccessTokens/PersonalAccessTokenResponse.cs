using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens;

public sealed record PersonalAccessTokenResponse(
    Guid Id,
    string Name,
    string TokenPrefix,
    string Scope,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? LastUsedAtUtc,
    DateTimeOffset? RevokedAtUtc
)
{
    public static PersonalAccessTokenResponse From(PersonalAccessToken token) =>
        new(
            token.Id,
            token.Name,
            token.TokenPrefix,
            PersonalAccessTokenScopeNames.Format(token.Scope),
            token.CreatedAtUtc,
            token.ExpiresAtUtc,
            token.LastUsedAtUtc,
            token.RevokedAtUtc
        );
}
