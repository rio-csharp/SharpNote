using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Security;

public sealed class UserVault : Entity
{
    public const int MaxSaltLength = 64;

    public const int MaxVerifierLength = 512;

    private UserVault(
        Guid id,
        Guid userId,
        string saltBase64,
        int iterations,
        string keyVerifierCiphertext,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc
    )
        : base(id)
    {
        UserId = userId;
        SaltBase64 = saltBase64;
        Iterations = iterations;
        KeyVerifierCiphertext = keyVerifierCiphertext;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    private UserVault()
        : base(Guid.Empty)
    {
        SaltBase64 = string.Empty;
        KeyVerifierCiphertext = string.Empty;
    }

    public Guid UserId { get; private set; }

    public string SaltBase64 { get; private set; }

    public int Iterations { get; private set; }

    public string KeyVerifierCiphertext { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static UserVault Create(Guid userId, string saltBase64, int iterations, string keyVerifierCiphertext, DateTimeOffset nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(userId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(saltBase64);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyVerifierCiphertext);

        return new UserVault(Guid.NewGuid(), userId, saltBase64, iterations, keyVerifierCiphertext, nowUtc, nowUtc);
    }
}
