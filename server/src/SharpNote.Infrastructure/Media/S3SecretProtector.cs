using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Infrastructure.Notebooks;

namespace SharpNote.Infrastructure.Media;

internal sealed class S3SecretProtector : IStorageSecretProtector
{
    private const string VersionPrefix = "v1";
    private const int NonceLength = 12;
    private const int TagLength = 16;

    private readonly string _activeKeyId;
    private readonly byte[] _activeKey;
    private readonly Dictionary<string, byte[]> _keys;

    public S3SecretProtector(IOptions<AccessCodeEncryptionOptions> options)
    {
        var settings = options.Value;
        AccessCodeEncryptionOptions.TryReadKey(settings.Key, out _activeKey);
        _activeKeyId = settings.KeyId;
        _keys = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [_activeKeyId] = _activeKey };
        foreach (var (keyId, rawKey) in settings.PreviousKeys)
        {
            if (AccessCodeEncryptionOptions.TryReadKey(rawKey, out var bytes))
            {
                _keys.TryAdd(keyId, bytes);
            }
        }
    }

    public string Protect(Guid userId, string secretAccessKey)
    {
        var plaintext = Encoding.UTF8.GetBytes(secretAccessKey);
        var payload = new byte[NonceLength + TagLength + plaintext.Length];
        var nonce = payload.AsSpan(0, NonceLength);
        var tag = payload.AsSpan(NonceLength, TagLength);
        var ciphertext = payload.AsSpan(NonceLength + TagLength);
        var aad = Encoding.UTF8.GetBytes($"s3:{userId:N}");

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_activeKey, TagLength);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, aad);

        return $"{VersionPrefix}:{_activeKeyId}:{Convert.ToBase64String(payload)}";
    }

    public string Unprotect(Guid userId, string protectedValue)
    {
        var parts = protectedValue.Split(':', 3);
        if (parts.Length != 3 || parts[0] != VersionPrefix || !_keys.TryGetValue(parts[1], out var key))
        {
            throw new CryptographicException("Unsupported protected storage secret.");
        }

        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(parts[2]);
        }
        catch (FormatException exception)
        {
            throw new CryptographicException("Malformed protected storage secret.", exception);
        }

        if (payload.Length < NonceLength + TagLength)
        {
            throw new CryptographicException("Truncated protected storage secret.");
        }

        var nonce = payload.AsSpan(0, NonceLength);
        var tag = payload.AsSpan(NonceLength, TagLength);
        var ciphertext = payload.AsSpan(NonceLength + TagLength);
        var plaintext = new byte[ciphertext.Length];
        var aad = Encoding.UTF8.GetBytes($"s3:{userId:N}");

        using var aes = new AesGcm(key, TagLength);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, aad);

        return Encoding.UTF8.GetString(plaintext);
    }
}
