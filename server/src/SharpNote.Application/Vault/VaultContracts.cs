using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Security;

namespace SharpNote.Application.Vault;

public sealed record VaultStatusResponse(bool IsConfigured, bool IsUnlocked);

public static class VaultErrors
{
    public static Error AlreadyConfigured() =>
        Error.Conflict("vault.already_configured", "A vault passphrase is already configured for this account.");

    public static Error NotConfigured() => Error.Validation("vault.not_configured", "Please set up your personal vault passphrase first.");

    public static Error Locked() => Error.Forbidden("vault.locked", "Your vault is locked. Enter your vault passphrase to unlock it.");

    public static Error WeakPassphrase() =>
        Error.Validation("vault.weak_passphrase", "Vault passphrase must be at least 8 characters long.");

    public static Error InvalidPassphrase() => Error.Validation("vault.invalid_passphrase", "The vault passphrase is incorrect.");
}

public interface IUserVaultRepository
{
    Task<UserVault?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    void Add(UserVault vault);

    void Remove(UserVault vault);
}

public interface IUserVaultSessionStore
{
    void SetKey(Guid userId, byte[] key, TimeSpan ttl);

    byte[]? TryGetKey(Guid userId);

    void Clear(Guid userId);
}

public interface IUserVaultCrypto
{
    int DefaultIterations { get; }

    string GenerateSaltBase64();

    byte[] DeriveKey(string passphrase, string saltBase64, int iterations);

    string CreateVerifier(byte[] key, Guid userId);

    bool VerifyKey(byte[] key, Guid userId, string verifierCiphertext);

    string Encrypt(byte[] key, Guid userId, string purpose, string plaintext);

    string Decrypt(byte[] key, Guid userId, string purpose, string ciphertext);
}
