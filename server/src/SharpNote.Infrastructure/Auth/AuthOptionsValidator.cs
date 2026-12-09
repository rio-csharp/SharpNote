using Microsoft.Extensions.Options;

namespace SharpNote.Infrastructure.Auth;

internal sealed class AuthOptionsValidator : IValidateOptions<AuthOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthOptions options) =>
        options.RefreshTokenLifetimeDays > 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("'Auth:RefreshTokenLifetimeDays' must be positive.");
}
