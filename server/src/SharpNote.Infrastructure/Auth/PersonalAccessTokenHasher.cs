using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using SharpNote.Application.PersonalAccessTokens.Abstractions;

namespace SharpNote.Infrastructure.Auth;

internal sealed class PersonalAccessTokenHasher : IPersonalAccessTokenHasher
{
    public const string PrefixMarker = "sn_pat_";
    private const int TokenByteCount = 32;
    private const int DisplaySuffixLength = 8;

    public (string Plaintext, string Prefix, string Hash) Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenByteCount);
        var encoded = Base64Url.EncodeToString(bytes);
        var plaintext = string.Concat(PrefixMarker, encoded);
        var prefix = string.Concat(PrefixMarker, encoded.AsSpan(0, DisplaySuffixLength));
        return (plaintext, prefix, HashToken(bytes));
    }

    public bool HasExpectedPrefix(string token) => token.StartsWith(PrefixMarker, StringComparison.Ordinal);

    public string? TryComputeHash(string token)
    {
        if (!HasExpectedPrefix(token))
        {
            return null;
        }

        var encodedSpan = token.AsSpan(PrefixMarker.Length);
        var bytes = new byte[TokenByteCount];
        var status = Base64Url.DecodeFromChars(encodedSpan, bytes, out _, out var written);

        if (status != OperationStatus.Done || written != TokenByteCount)
        {
            return null;
        }

        return HashToken(bytes);
    }

    private static string HashToken(byte[] tokenBytes) => Convert.ToHexString(SHA256.HashData(tokenBytes));
}
