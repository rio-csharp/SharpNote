using System.Buffers;
using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Application.Auth;
using SharpNote.Application.OAuth;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Infrastructure.Auth;

namespace SharpNote.Infrastructure.OAuth;

internal sealed class OAuthTokenGenerator(IJwtSigningKeyProvider signingKeyProvider, IOAuthSettings settings) : IOAuthTokenGenerator
{
    private const int OpaqueByteCount = 32;
    private static readonly JsonWebTokenHandler TokenHandler = new();

    public string GenerateClientId() => $"sn_client_{Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16))}";

    public (string Plaintext, string Hash) GenerateOpaqueToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(OpaqueByteCount);
        return (Base64Url.EncodeToString(bytes), Convert.ToHexString(SHA256.HashData(bytes)));
    }

    public string? TryComputeOpaqueTokenHash(string token)
    {
        var bytes = new byte[OpaqueByteCount];
        var status = Base64Url.DecodeFromChars(token.AsSpan(), bytes, out _, out var written);
        if (status != OperationStatus.Done || written != OpaqueByteCount)
        {
            return null;
        }

        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public bool VerifyPkceS256(string codeVerifier, string expectedCodeChallenge)
    {
        if (codeVerifier.Length is < 43 or > 128)
        {
            return false;
        }

        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        var computed = Base64Url.EncodeToString(hash);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(expectedCodeChallenge));
    }

    public (string AccessToken, int ExpiresInSeconds) GenerateAccessToken(
        Guid userId,
        string clientId,
        string scope,
        string resource,
        DateTimeOffset nowUtc
    )
    {
        var expiresAtUtc = nowUtc + settings.AccessTokenLifetime;
        var claims = new List<Claim>
        {
            new(AuthClaims.Subject, userId.ToString()),
            new(AuthClaims.TokenId, Guid.CreateVersion7().ToString()),
            new("client_id", clientId),
        };

        foreach (var singleScope in OAuthScopeCatalog.Split(scope))
        {
            claims.Add(new Claim(AuthClaims.Scope, singleScope));
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.PublicBaseUrl,
            Audience = resource,
            Subject = new ClaimsIdentity(claims),
            NotBefore = nowUtc.UtcDateTime,
            IssuedAt = nowUtc.UtcDateTime,
            Expires = expiresAtUtc.UtcDateTime,
            SigningCredentials = signingKeyProvider.SigningCredentials,
        };

        return (TokenHandler.CreateToken(descriptor), (int)settings.AccessTokenLifetime.TotalSeconds);
    }
}
