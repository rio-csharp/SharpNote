using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using SharpNote.Application.Vault;

namespace SharpNote.Infrastructure.Vault;

internal sealed class UserVaultCrypto : IUserVaultCrypto
{
    private const string VersionPrefix = "v2";
    private const string VerifierPlaintext = "sharpnote-vault-v1";
    private const int SaltLength = 16;
    private const int KeyLength = 32;
    private const int NonceLength = 12;
    private const int TagLength = 16;

    public int DefaultIterations => 210_000;

    public string GenerateSaltBase64()
    {
        Span<byte> salt = stackalloc byte[SaltLength];
        RandomNumberGenerator.Fill(salt);
        return Convert.ToBase64String(salt);
    }

    public byte[] DeriveKey(string passphrase, string saltBase64, int iterations)
    {
        var salt = Convert.FromBase64String(saltBase64);
        return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), salt, iterations, HashAlgorithmName.SHA256, KeyLength);
    }

    public string CreateVerifier(byte[] key, Guid userId) => Encrypt(key, userId, "vault-check", VerifierPlaintext);

    public bool VerifyKey(byte[] key, Guid userId, string verifierCiphertext)
    {
        try
        {
            var decrypted = Decrypt(key, userId, "vault-check", verifierCiphertext);
            return string.Equals(decrypted, VerifierPlaintext, StringComparison.Ordinal);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    public string Encrypt(byte[] key, Guid userId, string purpose, string plaintext)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var payload = new byte[NonceLength + TagLength + plainBytes.Length];
        var nonce = payload.AsSpan(0, NonceLength);
        var tag = payload.AsSpan(NonceLength, TagLength);
        var ciphertext = payload.AsSpan(NonceLength + TagLength);
        var aad = Encoding.UTF8.GetBytes($"{purpose}:{userId:N}");

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(key, TagLength);
        aes.Encrypt(nonce, plainBytes, ciphertext, tag, aad);

        return $"{VersionPrefix}:{Convert.ToBase64String(payload)}";
    }

    public string Decrypt(byte[] key, Guid userId, string purpose, string ciphertext)
    {
        var parts = ciphertext.Split(':', 2);
        if (parts.Length != 2 || parts[0] != VersionPrefix)
        {
            throw new CryptographicException("Unsupported vault ciphertext version.");
        }

        var payload = Convert.FromBase64String(parts[1]);
        if (payload.Length < NonceLength + TagLength)
        {
            throw new CryptographicException("Malformed vault ciphertext.");
        }

        var nonce = payload.AsSpan(0, NonceLength);
        var tag = payload.AsSpan(NonceLength, TagLength);
        var cipherBytes = payload.AsSpan(NonceLength + TagLength);
        var plainBytes = new byte[cipherBytes.Length];
        var aad = Encoding.UTF8.GetBytes($"{purpose}:{userId:N}");

        using var aes = new AesGcm(key, TagLength);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes, aad);

        return Encoding.UTF8.GetString(plainBytes);
    }
}

internal sealed class InMemoryUserVaultSessionStore(TimeProvider timeProvider) : IUserVaultSessionStore
{
    private readonly ConcurrentDictionary<Guid, VaultKeyEntry> _entries = new();

    public void SetKey(Guid userId, byte[] key, TimeSpan ttl)
    {
        var copy = new byte[key.Length];
        Buffer.BlockCopy(key, 0, copy, 0, key.Length);
        var expiresAt = timeProvider.GetUtcNow().Add(ttl);

        _entries.AddOrUpdate(
            userId,
            _ => new VaultKeyEntry(copy, expiresAt, ttl),
            (_, existing) =>
            {
                CryptographicOperations.ZeroMemory(existing.Key);
                return new VaultKeyEntry(copy, expiresAt, ttl);
            }
        );
    }

    public byte[]? TryGetKey(Guid userId)
    {
        if (!_entries.TryGetValue(userId, out var entry))
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        if (now >= entry.ExpiresAtUtc)
        {
            Clear(userId);
            return null;
        }

        entry.ExpiresAtUtc = now.Add(entry.Ttl);
        var copy = new byte[entry.Key.Length];
        Buffer.BlockCopy(entry.Key, 0, copy, 0, entry.Key.Length);
        return copy;
    }

    public void Clear(Guid userId)
    {
        if (_entries.TryRemove(userId, out var entry))
        {
            CryptographicOperations.ZeroMemory(entry.Key);
        }
    }

    private sealed class VaultKeyEntry(byte[] key, DateTimeOffset expiresAtUtc, TimeSpan ttl)
    {
        public byte[] Key { get; } = key;

        public DateTimeOffset ExpiresAtUtc { get; set; } = expiresAtUtc;

        public TimeSpan Ttl { get; } = ttl;
    }
}
