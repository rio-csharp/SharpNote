using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace SharpNote.Infrastructure.Auth;

internal sealed class SymmetricJwtSigningKeyProvider : IJwtSigningKeyProvider
{
    private static readonly string[] AllowedAlgorithms = [SecurityAlgorithms.HmacSha256];

    public SymmetricJwtSigningKeyProvider(IOptions<JwtOptions> options)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Value.SigningKey));
        ValidationKey = key;
        SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    public SigningCredentials SigningCredentials { get; }

    public SecurityKey ValidationKey { get; }

    public IReadOnlyCollection<string> ValidAlgorithms => AllowedAlgorithms;
}
