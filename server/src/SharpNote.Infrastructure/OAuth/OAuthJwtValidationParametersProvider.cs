using Microsoft.IdentityModel.Tokens;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Infrastructure.Auth;

namespace SharpNote.Infrastructure.OAuth;

public interface IOAuthJwtValidationParametersProvider
{
    TokenValidationParameters CreateParameters();
}

internal sealed class OAuthJwtValidationParametersProvider(IJwtSigningKeyProvider signingKeys, IOAuthSettings oauthSettings)
    : IOAuthJwtValidationParametersProvider
{
    public TokenValidationParameters CreateParameters() =>
        new()
        {
            ValidateIssuer = true,
            ValidIssuer = oauthSettings.PublicBaseUrl,
            ValidateAudience = true,
            ValidAudience = oauthSettings.McpResourceUri,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKeys.ValidationKey,
            ValidAlgorithms = signingKeys.ValidAlgorithms,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
}
