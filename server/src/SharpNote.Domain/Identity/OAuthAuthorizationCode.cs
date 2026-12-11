using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class OAuthAuthorizationCode : Entity
{
    public const int MaxClientIdLength = 512;
    public const int MaxClientNameLength = 120;
    public const int MaxRedirectUriLength = 2048;
    public const int MaxScopeLength = 128;
    public const int MaxResourceLength = 512;
    public const int MaxCodeChallengeLength = 128;

    private OAuthAuthorizationCode()
        : base(Guid.Empty) { }

    private OAuthAuthorizationCode(
        Guid id,
        string codeHash,
        string clientId,
        string clientName,
        Guid userId,
        string redirectUri,
        string scope,
        string resource,
        string codeChallenge,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc
    )
        : base(id)
    {
        CodeHash = codeHash;
        ClientId = clientId;
        ClientName = clientName;
        UserId = userId;
        RedirectUri = redirectUri;
        Scope = scope;
        Resource = resource;
        CodeChallenge = codeChallenge;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public string CodeHash { get; private set; } = string.Empty;

    public string ClientId { get; private set; } = string.Empty;

    public string ClientName { get; private set; } = string.Empty;

    public Guid UserId { get; private set; }

    public string RedirectUri { get; private set; } = string.Empty;

    public string Scope { get; private set; } = string.Empty;

    public string Resource { get; private set; } = string.Empty;

    public string CodeChallenge { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? ConsumedAtUtc { get; private set; }

    public bool IsActive(DateTimeOffset nowUtc) => ConsumedAtUtc is null && nowUtc < ExpiresAtUtc;

    public void Consume(DateTimeOffset consumedAtUtc)
    {
        if (ConsumedAtUtc is not null)
        {
            return;
        }

        ConsumedAtUtc = consumedAtUtc;
    }

    public static OAuthAuthorizationCode Create(
        string codeHash,
        string clientId,
        string clientName,
        Guid userId,
        string redirectUri,
        string scope,
        string resource,
        string codeChallenge,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("The user ID is required.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        ArgumentException.ThrowIfNullOrWhiteSpace(codeChallenge);

        if (expiresAtUtc <= createdAtUtc)
        {
            throw new ArgumentException("Authorization code must expire after creation.", nameof(expiresAtUtc));
        }

        return new OAuthAuthorizationCode(
            Guid.CreateVersion7(),
            codeHash,
            clientId.Trim(),
            clientName.Trim(),
            userId,
            redirectUri.Trim(),
            scope.Trim(),
            resource.Trim(),
            codeChallenge.Trim(),
            createdAtUtc,
            expiresAtUtc
        );
    }
}
