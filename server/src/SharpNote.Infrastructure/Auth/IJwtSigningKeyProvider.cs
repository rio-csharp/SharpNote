using Microsoft.IdentityModel.Tokens;

namespace SharpNote.Infrastructure.Auth;

internal interface IJwtSigningKeyProvider
{
    SigningCredentials SigningCredentials { get; }

    SecurityKey ValidationKey { get; }

    IReadOnlyCollection<string> ValidAlgorithms { get; }
}
