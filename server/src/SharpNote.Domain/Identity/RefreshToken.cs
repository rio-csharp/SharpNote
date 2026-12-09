using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class RefreshToken : Entity
{
    private RefreshToken()
        : base(Guid.Empty) { }

    private RefreshToken(Guid id, Guid userId, Guid familyId, string tokenHash, DateTimeOffset createdAtUtc, DateTimeOffset expiresAtUtc)
        : base(id)
    {
        UserId = userId;
        FamilyId = familyId;
        TokenHash = tokenHash;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid UserId { get; private set; }

    public Guid FamilyId { get; private set; }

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

    public static RefreshToken Create(Guid userId, string tokenHash, DateTimeOffset createdAtUtc, DateTimeOffset expiresAtUtc)
    {
        Validate(userId, tokenHash, createdAtUtc, expiresAtUtc);

        return new RefreshToken(Guid.CreateVersion7(), userId, Guid.CreateVersion7(), tokenHash, createdAtUtc, expiresAtUtc);
    }

    public static RefreshToken CreateInFamily(
        Guid userId,
        Guid familyId,
        string tokenHash,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc
    )
    {
        Validate(userId, tokenHash, createdAtUtc, expiresAtUtc);

        if (familyId == Guid.Empty)
        {
            throw new ArgumentException("The family of a refresh token is required.", nameof(familyId));
        }

        return new RefreshToken(Guid.CreateVersion7(), userId, familyId, tokenHash, createdAtUtc, expiresAtUtc);
    }

    private static void Validate(Guid userId, string tokenHash, DateTimeOffset createdAtUtc, DateTimeOffset expiresAtUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("The owner of a refresh token is required.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (expiresAtUtc <= createdAtUtc)
        {
            throw new ArgumentException("A refresh token must expire after it was created.", nameof(expiresAtUtc));
        }
    }
}
