using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;
using System.Security.Claims;
using System.Text;

namespace SharpNote.Infrastructure.Auth;

internal sealed class JwtAccessTokenGenerator(JwtOptions options) : IAccessTokenGenerator
{
    private static readonly JsonWebTokenHandler Handler = new();

    private readonly SigningCredentials _signingCredentials = new(
        new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)),
        SecurityAlgorithms.HmacSha256);

    public AccessToken Generate(User user)
    {
        var issuedAt = DateTimeOffset.UtcNow;
        var expiresAt = issuedAt.AddMinutes(options.AccessTokenLifetimeMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([new Claim(AuthClaims.Subject, user.Id.ToString())]),
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = _signingCredentials,
        };

        return new AccessToken(Handler.CreateToken(descriptor), expiresAt);
    }
}
