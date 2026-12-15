using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Infrastructure.Auth;

internal sealed class RefreshTokenHasher : IRefreshTokenHasher
{
    private const int TokenByteCount = 64;

    public (string Plaintext, string Hash) Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenByteCount);
        return (Base64Url.EncodeToString(bytes), HashToken(bytes));
    }

    public string? TryComputeHash(string token)
    {
        var bytes = new byte[TokenByteCount];
        var status = Base64Url.DecodeFromChars(token.AsSpan(), bytes, out _, out var written);

        if (status != OperationStatus.Done || written != TokenByteCount)
        {
            return null;
        }

        return HashToken(bytes);
    }

    private static string HashToken(byte[] tokenBytes) => Convert.ToHexString(SHA256.HashData(tokenBytes));
}
