using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class User : Entity
{
    public const int MaxEmailLength = 256;
    public const int MinUserNameLength = 3;
    public const int MaxUserNameLength = 32;
    public const int MaxDisplayNameLength = 40;
    public const long DefaultStorageQuotaBytes = 1_073_741_824L;
    public const long DefaultMaxFileSizeBytes = 20_971_520L;

    private User()
        : base(Guid.Empty) { }

    private User(
        Guid id,
        string userName,
        string email,
        string displayName,
        string passwordHash,
        DateTimeOffset createdAtUtc,
        long storageQuotaBytes,
        long maxFileSizeBytes
    )
        : base(id)
    {
        UserName = userName;
        Email = email;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        CreatedAtUtc = createdAtUtc;
        StorageQuotaBytes = storageQuotaBytes;
        MaxFileSizeBytes = maxFileSizeBytes;
    }

    public string UserName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public long StorageQuotaBytes { get; private set; } = DefaultStorageQuotaBytes;

    public long MaxFileSizeBytes { get; private set; } = DefaultMaxFileSizeBytes;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static User Create(string userName, string email, string displayName, string passwordHash, DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        var normalizedUserName = userName.Trim();
        if (normalizedUserName.Length > MaxUserNameLength || normalizedUserName.Contains('@'))
        {
            throw new ArgumentException($"A user name cannot contain '@' or exceed {MaxUserNameLength} characters.", nameof(userName));
        }

        var normalizedEmail = email.Trim();
        if (normalizedEmail.Length > MaxEmailLength)
        {
            throw new ArgumentException($"An email address cannot exceed {MaxEmailLength} characters.", nameof(email));
        }

        var normalizedDisplayName = displayName.Trim();
        if (normalizedDisplayName.Length > MaxDisplayNameLength)
        {
            throw new ArgumentException($"A display name cannot exceed {MaxDisplayNameLength} characters.", nameof(displayName));
        }

        return new User(
            Guid.CreateVersion7(),
            normalizedUserName,
            normalizedEmail,
            normalizedDisplayName,
            passwordHash,
            createdAtUtc,
            DefaultStorageQuotaBytes,
            DefaultMaxFileSizeBytes
        );
    }

    public void ChangePasswordHash(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
    }
}
