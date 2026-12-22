using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class RefreshToken : Entity
{
    private RefreshToken()
        : base(Guid.Empty) { }

    private RefreshToken(Guid id, Guid sessionId, string tokenHash, DateTimeOffset createdAtUtc, DateTimeOffset expiresAtUtc)
        : base(id)
    {
        SessionId = sessionId;
        TokenHash = tokenHash;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid SessionId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public RefreshTokenRevocationReason? RevokedReason { get; private set; }

    public bool IsActive(DateTimeOffset nowUtc) => RevokedAtUtc is null && nowUtc < ExpiresAtUtc;

    public void Revoke(DateTimeOffset revokedAtUtc, RefreshTokenRevocationReason reason)
    {
        if (RevokedAtUtc is not null)
        {
            return;
        }

        RevokedAtUtc = revokedAtUtc;
        RevokedReason = reason;
    }

    public static RefreshToken Create(Guid sessionId, string tokenHash, DateTimeOffset createdAtUtc, DateTimeOffset expiresAtUtc)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("The session of a refresh token is required.", nameof(sessionId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (expiresAtUtc <= createdAtUtc)
        {
            throw new ArgumentException("A refresh token must expire after it was created.", nameof(expiresAtUtc));
        }

        return new RefreshToken(Guid.CreateVersion7(), sessionId, tokenHash, createdAtUtc, expiresAtUtc);
    }
}
