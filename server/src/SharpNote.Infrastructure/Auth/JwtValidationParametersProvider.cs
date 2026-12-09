using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace SharpNote.Infrastructure.Auth;

internal sealed class JwtValidationParametersProvider(IOptions<JwtOptions> options, IJwtSigningKeyProvider signingKeys)
    : IJwtValidationParametersProvider
{
    public TokenValidationParameters CreateParameters()
    {
        var settings = options.Value;
        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = settings.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKeys.ValidationKey,
            ValidAlgorithms = signingKeys.ValidAlgorithms,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    }
}
