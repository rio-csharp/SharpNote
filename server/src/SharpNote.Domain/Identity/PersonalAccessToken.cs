using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class PersonalAccessToken : Entity
{
    public const int MaxNameLength = 100;
    public const int MaxPrefixLength = 24;

    private PersonalAccessToken()
        : base(Guid.Empty) { }

    private PersonalAccessToken(
        Guid id,
        Guid userId,
        string name,
        string tokenPrefix,
        string tokenHash,
        PersonalAccessTokenScope scope,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expiresAtUtc
    )
        : base(id)
    {
        UserId = userId;
        Name = name;
        TokenPrefix = tokenPrefix;
        TokenHash = tokenHash;
        Scope = scope;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid UserId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string TokenPrefix { get; private set; } = string.Empty;

    public string TokenHash { get; private set; } = string.Empty;

    public PersonalAccessTokenScope Scope { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? ExpiresAtUtc { get; private set; }

    public DateTimeOffset? LastUsedAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public bool IsActive(DateTimeOffset nowUtc) => IsActive(ExpiresAtUtc, RevokedAtUtc, nowUtc);

    public static bool IsActive(DateTimeOffset? expiresAtUtc, DateTimeOffset? revokedAtUtc, DateTimeOffset nowUtc) =>
        revokedAtUtc is null && (expiresAtUtc is null || nowUtc < expiresAtUtc.Value);

    public void Revoke(DateTimeOffset revokedAtUtc)
    {
        if (RevokedAtUtc is not null)
        {
            return;
        }

        RevokedAtUtc = revokedAtUtc;
    }

    public void MarkUsed(DateTimeOffset usedAtUtc)
    {
        if (LastUsedAtUtc is null || usedAtUtc > LastUsedAtUtc.Value)
        {
            LastUsedAtUtc = usedAtUtc;
        }
    }

    public static PersonalAccessToken Create(
        Guid userId,
        string name,
        string tokenPrefix,
        string tokenHash,
        PersonalAccessTokenScope scope,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expiresAtUtc
    )
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("The owner of a personal access token is required.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmedName = name.Trim();
        if (trimmedName.Length > MaxNameLength)
        {
            throw new ArgumentException($"Token name must be at most {MaxNameLength} characters.", nameof(name));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(tokenPrefix);
        var trimmedPrefix = tokenPrefix.Trim();
        if (trimmedPrefix.Length > MaxPrefixLength)
        {
            throw new ArgumentException($"Token prefix must be at most {MaxPrefixLength} characters.", nameof(tokenPrefix));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (!Enum.IsDefined(scope))
        {
            throw new ArgumentOutOfRangeException(nameof(scope), "The personal access token scope is not valid.");
        }

        if (expiresAtUtc is not null && expiresAtUtc.Value <= createdAtUtc)
        {
            throw new ArgumentException("A personal access token must expire after it was created.", nameof(expiresAtUtc));
        }

        return new PersonalAccessToken(
            Guid.CreateVersion7(),
            userId,
            trimmedName,
            trimmedPrefix,
            tokenHash,
            scope,
            createdAtUtc,
            expiresAtUtc
        );
    }
}
