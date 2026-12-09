using Microsoft.IdentityModel.Tokens;

namespace SharpNote.Infrastructure.Auth;

public interface IJwtValidationParametersProvider
{
    TokenValidationParameters CreateParameters();
}
