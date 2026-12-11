using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class OAuthRefreshToken : Entity
{
    private OAuthRefreshToken()
        : base(Guid.Empty) { }

    private OAuthRefreshToken(
        Guid id,
        Guid familyId,
        string clientId,
        string clientName,
        Guid userId,
        string tokenHash,
        string scope,
        string resource,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc
    )
        : base(id)
    {
        FamilyId = familyId;
        ClientId = clientId;
        ClientName = clientName;
        UserId = userId;
        TokenHash = tokenHash;
        Scope = scope;
        Resource = resource;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid FamilyId { get; private set; }

    public string ClientId { get; private set; } = string.Empty;

    public string ClientName { get; private set; } = string.Empty;

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public string Scope { get; private set; } = string.Empty;

    public string Resource { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? LastUsedAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public bool IsActive(DateTimeOffset nowUtc) => RevokedAtUtc is null && nowUtc < ExpiresAtUtc;

    public void Revoke(DateTimeOffset revokedAtUtc)
    {
        if (RevokedAtUtc is not null)
        {
            return;
        }

        RevokedAtUtc = revokedAtUtc;
    }

    public static OAuthRefreshToken Create(
        string clientId,
        string clientName,
        Guid userId,
        string tokenHash,
        string scope,
        string resource,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc
    ) => CreateInFamily(Guid.CreateVersion7(), clientId, clientName, userId, tokenHash, scope, resource, createdAtUtc, expiresAtUtc);

    public static OAuthRefreshToken CreateInFamily(
        Guid familyId,
        string clientId,
        string clientName,
        Guid userId,
        string tokenHash,
        string scope,
        string resource,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc
    )
    {
        if (familyId == Guid.Empty)
        {
            throw new ArgumentException("The token family ID is required.", nameof(familyId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("The user ID is required.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);

        if (expiresAtUtc <= createdAtUtc)
        {
            throw new ArgumentException("Refresh token must expire after creation.", nameof(expiresAtUtc));
        }

        return new OAuthRefreshToken(
            Guid.CreateVersion7(),
            familyId,
            clientId.Trim(),
            clientName.Trim(),
            userId,
            tokenHash,
            scope.Trim(),
            resource.Trim(),
            createdAtUtc,
            expiresAtUtc
        );
    }
}
