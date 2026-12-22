using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Abstractions;

public interface IOAuthAuthorizationCodeStore
{
    void Add(OAuthAuthorizationCode code);

    Task<OAuthAuthorizationCode?> FindByHashAsync(string codeHash, CancellationToken cancellationToken);

    Task<bool> TryConsumeAsync(Guid codeId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

public interface IOAuthGrantStore
{
    void Add(OAuthGrant grant);

    Task<OAuthGrant?> FindBySessionIdAsync(Guid sessionId, CancellationToken cancellationToken);

    Task AcquireUserClientLockAsync(Guid userId, string clientId, CancellationToken cancellationToken);

    Task<bool> HasActiveGrantAsync(Guid userId, string clientId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<int> ReplaceActiveGrantsAsync(Guid userId, string clientId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<ActiveOAuthGrant>> ListActiveByUserAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

public sealed record ActiveOAuthGrant(
    Guid SessionId,
    string ClientId,
    string ClientName,
    string Scope,
    string Resource,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc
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
