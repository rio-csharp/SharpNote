using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class User : Entity
{
    public const int MaxEmailLength = 256;
    public const int MaxUserNameLength = 32;
    public const int MaxDisplayNameLength = 40;

    private User() : base(Guid.Empty)
    {
    }

    private User(Guid id, string userName, string email, string displayName, string passwordHash, DateTimeOffset createdAtUtc)
        : base(id)
    {
        UserName = userName;
        Email = email;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        CreatedAtUtc = createdAtUtc;
    }

    public string UserName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static User Create(string userName, string email, string displayName, string passwordHash, DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        return new User(Guid.CreateVersion7(), userName, email, displayName, passwordHash, createdAtUtc);
    }
}
