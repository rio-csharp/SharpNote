using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Infrastructure.Notebooks;

namespace SharpNote.Infrastructure.Media;

internal sealed class HmacMediaUrlSigner : IMediaUrlSigner
{
    private readonly byte[] _key;
    private readonly TimeProvider _timeProvider;

    public HmacMediaUrlSigner(IOptions<AccessCodeEncryptionOptions> options, TimeProvider timeProvider)
    {
        AccessCodeEncryptionOptions.TryReadKey(options.Value.Key, out _key);
        _timeProvider = timeProvider;
    }

    public string SignRelativeUrl(Guid mediaId, TimeSpan lifetime)
    {
        var exp = _timeProvider.GetUtcNow().Add(lifetime).ToUnixTimeSeconds();
        var sig = ComputeSignature(mediaId, exp);
        return $"/api/media/{mediaId}?exp={exp.ToString(CultureInfo.InvariantCulture)}&sig={sig}";
    }

    public bool Verify(Guid mediaId, long expiresUnixSeconds, string signature)
    {
        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        if (_timeProvider.GetUtcNow().ToUnixTimeSeconds() > expiresUnixSeconds)
        {
            return false;
        }

        var expected = ComputeSignature(mediaId, expiresUnixSeconds);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature.Trim()));
    }

    private string ComputeSignature(Guid mediaId, long expiresUnixSeconds)
    {
        var payload = Encoding.ASCII.GetBytes($"media:{mediaId:N}:{expiresUnixSeconds.ToString(CultureInfo.InvariantCulture)}");
        using var hmac = new HMACSHA256(_key);
        var hash = hmac.ComputeHash(payload);
        return Convert.ToHexStringLower(hash);
    }
}
