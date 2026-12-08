using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Options;
using SharpNote.Domain.Notebooks;
using System.Security.Cryptography;
using System.Text;

namespace SharpNote.Infrastructure.Notebooks;

public sealed class AccessCodeProtector
{
    private const int NonceLength = 12;
    private const int TagLength = 16;

    public const int ProtectedLength = (NonceLength + TagLength + NotebookAccessCodeFormat.FormattedLength + 2) / 3 * 4;

    private readonly byte[] _key;

    public AccessCodeProtector(IOptions<AccessCodeEncryptionOptions> options)
    {
        if (!AccessCodeEncryptionOptions.TryReadKey(options.Value.Key, out _key))
        {
            throw new InvalidOperationException($"'{AccessCodeEncryptionOptions.SectionName}:Key' must be a base64-encoded {AccessCodeEncryptionOptions.KeyLength}-byte key.");
        }

        Converter = new ValueConverter<AccessCode, string>(code => Protect(code), value => Unprotect(value));
    }

    public ValueConverter<AccessCode, string> Converter { get; }

    public string Protect(AccessCode code)
    {
        var plaintext = Encoding.UTF8.GetBytes(code.Reveal());
        var payload = new byte[NonceLength + TagLength + plaintext.Length];
        var nonce = payload.AsSpan(0, NonceLength);
        var tag = payload.AsSpan(NonceLength, TagLength);
        var ciphertext = payload.AsSpan(NonceLength + TagLength);

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key, TagLength);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        return Convert.ToBase64String(payload);
    }

    public AccessCode Unprotect(string value)
    {
        var payload = Convert.FromBase64String(value);

        if (payload.Length <= NonceLength + TagLength)
        {
            throw new CryptographicException("The protected access code is malformed.");
        }

        var nonce = payload.AsSpan(0, NonceLength);
        var tag = payload.AsSpan(NonceLength, TagLength);
        var ciphertext = payload.AsSpan(NonceLength + TagLength);
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(_key, TagLength);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);

        return AccessCode.Parse(Encoding.UTF8.GetString(plaintext));
    }
}
