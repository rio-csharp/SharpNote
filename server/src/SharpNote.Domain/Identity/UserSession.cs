using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class UserSession : Entity
{
    private UserSession()
        : base(Guid.Empty) { }

    private UserSession(Guid id, Guid userId, SessionType type, DateTimeOffset createdAtUtc, DateTimeOffset expiresAtUtc)
        : base(id)
    {
        UserId = userId;
        Type = type;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid UserId { get; private set; }

    public SessionType Type { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? LastRefreshedAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public SessionRevocationReason? RevokedReason { get; private set; }

    public bool IsActive(DateTimeOffset nowUtc) => RevokedAtUtc is null && nowUtc < ExpiresAtUtc;

    public void RecordRefresh(DateTimeOffset refreshedAtUtc, DateTimeOffset expiresAtUtc)
    {
        if (expiresAtUtc <= refreshedAtUtc)
        {
            throw new ArgumentException("A refreshed session must expire after it was refreshed.", nameof(expiresAtUtc));
        }

        LastRefreshedAtUtc = refreshedAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public void Revoke(DateTimeOffset revokedAtUtc, SessionRevocationReason reason)
    {
        if (RevokedAtUtc is not null)
        {
            return;
        }

        RevokedAtUtc = revokedAtUtc;
        RevokedReason = reason;
    }

    public static UserSession Create(Guid userId, SessionType type, DateTimeOffset createdAtUtc, DateTimeOffset expiresAtUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("The owner of a session is required.", nameof(userId));
        }

        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), "The session type is not valid.");
        }

        if (expiresAtUtc <= createdAtUtc)
        {
            throw new ArgumentException("A session must expire after it was created.", nameof(expiresAtUtc));
        }

        return new UserSession(Guid.CreateVersion7(), userId, type, createdAtUtc, expiresAtUtc);
    }
}
