using System.Text;
using Microsoft.Extensions.Options;

namespace SharpNote.Infrastructure.Auth;

internal sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("'Jwt:Issuer' is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("'Jwt:Audience' is required.");
        }

        if (string.IsNullOrEmpty(options.SigningKey) || Encoding.UTF8.GetByteCount(options.SigningKey) < JwtOptions.MinimumSigningKeyLength)
        {
            failures.Add($"'Jwt:SigningKey' must be at least {JwtOptions.MinimumSigningKeyLength} bytes long.");
        }

        if (options.AccessTokenLifetimeMinutes <= 0)
        {
            failures.Add("'Jwt:AccessTokenLifetimeMinutes' must be positive.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
