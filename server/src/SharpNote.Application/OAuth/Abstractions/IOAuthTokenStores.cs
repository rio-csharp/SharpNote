using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Abstractions;

public interface IOAuthAuthorizationCodeStore
{
    void Add(OAuthAuthorizationCode code);

    Task<OAuthAuthorizationCode?> FindByHashAsync(string codeHash, CancellationToken cancellationToken);

    Task<bool> TryConsumeAsync(Guid codeId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

public interface IOAuthRefreshTokenStore
{
    void Add(OAuthRefreshToken token);

    Task<OAuthRefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task AcquireFamilyLockAsync(Guid familyId, CancellationToken cancellationToken);

    Task<bool> TryRevokeActiveAsync(Guid tokenId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(Guid familyId, DateTimeOffset revokedAtUtc, CancellationToken cancellationToken);

    Task<int> RevokeFamilyForUserAsync(Guid familyId, Guid userId, DateTimeOffset revokedAtUtc, CancellationToken cancellationToken);

    Task<int> DeleteFamilyForUserAsync(Guid familyId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<OAuthGrantFamily>> ListFamiliesByUserAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

public sealed record OAuthGrantFamily(
    Guid FamilyId,
    string ClientId,
    string ClientName,
    string Scope,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    bool IsRevoked
);

public interface IOAuthTokenGenerator
{
    string GenerateClientId();

    (string Plaintext, string Hash) GenerateOpaqueToken();

    string? TryComputeOpaqueTokenHash(string token);

    bool VerifyPkceS256(string codeVerifier, string expectedCodeChallenge);

    (string AccessToken, int ExpiresInSeconds) GenerateAccessToken(
        Guid userId,
        string clientId,
        string scope,
        string resource,
        DateTimeOffset nowUtc
    );
}
