using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Notebooks;

public sealed class AccessCodeProtector : IAccessCodeProtector
{
    private const string VersionPrefix = "v1";
    private const int NonceLength = 12;
    private const int TagLength = 16;

    private readonly string _activeKeyId;
    private readonly byte[] _activeKey;
    private readonly Dictionary<string, byte[]> _keys;

    public AccessCodeProtector(IOptions<AccessCodeEncryptionOptions> options)
    {
        var settings = options.Value;
        if (!AccessCodeEncryptionOptions.IsValidKeyId(settings.KeyId))
        {
            throw new InvalidOperationException(
                $"'{AccessCodeEncryptionOptions.SectionName}:KeyId' must be 1-{AccessCodeEncryptionOptions.MaxKeyIdLength} characters without ':'."
            );
        }

        if (!AccessCodeEncryptionOptions.TryReadKey(settings.Key, out _activeKey))
        {
            throw new InvalidOperationException(
                $"'{AccessCodeEncryptionOptions.SectionName}:Key' must be a base64-encoded {AccessCodeEncryptionOptions.KeyLength}-byte key."
            );
        }

        _activeKeyId = settings.KeyId;
        _keys = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [_activeKeyId] = _activeKey };

        foreach (var (keyId, rawKey) in settings.PreviousKeys)
        {
            if (!AccessCodeEncryptionOptions.IsValidKeyId(keyId) || !AccessCodeEncryptionOptions.TryReadKey(rawKey, out var bytes))
            {
                throw new InvalidOperationException($"'{AccessCodeEncryptionOptions.SectionName}:PreviousKeys:{keyId}' is invalid.");
            }

            if (string.Equals(keyId, _activeKeyId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"'{AccessCodeEncryptionOptions.SectionName}:PreviousKeys:{keyId}' must not collide with the active KeyId."
                );
            }

            _keys.Add(keyId, bytes);
        }
    }

    public string Protect(Guid notebookId, AccessCode code)
    {
        var plaintext = Encoding.UTF8.GetBytes(code.Reveal());
        var payload = new byte[NonceLength + TagLength + plaintext.Length];
        var nonce = payload.AsSpan(0, NonceLength);
        var tag = payload.AsSpan(NonceLength, TagLength);
        var ciphertext = payload.AsSpan(NonceLength + TagLength);
        Span<byte> associatedData = stackalloc byte[16];
        notebookId.TryWriteBytes(associatedData);

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_activeKey, TagLength);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);

        return $"{VersionPrefix}:{_activeKeyId}:{Convert.ToBase64String(payload)}";
    }

    public AccessCode Unprotect(Guid notebookId, string value)
    {
        var parts = value.Split(':', 3);
        if (parts.Length != 3 || parts[0] != VersionPrefix || !_keys.TryGetValue(parts[1], out var key))
        {
            throw new CryptographicException("The protected access code version or key identifier is unsupported.");
        }

        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(parts[2]);
        }
        catch (FormatException exception)
        {
            throw new CryptographicException("The protected access code is malformed.", exception);
        }

        if (payload.Length <= NonceLength + TagLength)
        {
            throw new CryptographicException("The protected access code is malformed.");
        }

        var nonce = payload.AsSpan(0, NonceLength);
        var tag = payload.AsSpan(NonceLength, TagLength);
        var ciphertext = payload.AsSpan(NonceLength + TagLength);
        var plaintext = new byte[ciphertext.Length];
        Span<byte> associatedData = stackalloc byte[16];
        notebookId.TryWriteBytes(associatedData);

        using var aes = new AesGcm(key, TagLength);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);

        return AccessCode.Parse(Encoding.UTF8.GetString(plaintext));
    }

    public bool TryUnprotect(Guid notebookId, string value, out AccessCode code)
    {
        try
        {
            code = Unprotect(notebookId, value);
            return true;
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            code = null!;
            return false;
        }
    }
}
