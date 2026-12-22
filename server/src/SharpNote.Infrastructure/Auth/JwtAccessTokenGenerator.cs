using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Auth;

internal sealed class JwtAccessTokenGenerator(IOptions<JwtOptions> options, IJwtSigningKeyProvider signingKeys, TimeProvider timeProvider)
    : IAccessTokenGenerator
{
    private static readonly JsonWebTokenHandler Handler = new();

    private readonly JwtOptions _options = options.Value;

    public AccessToken Generate(User user, Guid sessionId)
    {
        var issuedAt = timeProvider.GetUtcNow();
        var expiresAt = issuedAt.AddMinutes(_options.AccessTokenLifetimeMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([
                new Claim(AuthClaims.Subject, user.Id.ToString()),
                new Claim(AuthClaims.SessionId, sessionId.ToString()),
            ]),
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = signingKeys.SigningCredentials,
        };

        return new AccessToken(Handler.CreateToken(descriptor), expiresAt);
    }
}
