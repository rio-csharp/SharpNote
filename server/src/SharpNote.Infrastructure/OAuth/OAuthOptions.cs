using Microsoft.Extensions.Options;
using SharpNote.Application.OAuth.Abstractions;

namespace SharpNote.Infrastructure.OAuth;

public sealed class OAuthOptions
{
    public const string SectionName = "OAuth";

    public string PublicBaseUrl { get; set; } = string.Empty;

    public string WebBaseUrl { get; set; } = string.Empty;

    public int AccessTokenLifetimeMinutes { get; set; } = 60;

    public int RefreshTokenLifetimeDays { get; set; } = 30;

    public int AuthorizationCodeLifetimeSeconds { get; set; } = 300;
}

internal sealed class OAuthOptionsValidator : IValidateOptions<OAuthOptions>
{
    public ValidateOptionsResult Validate(string? name, OAuthOptions options)
    {
        var failures = new List<string>();

        if (!IsValidBaseUrl(options.PublicBaseUrl))
        {
            failures.Add("'OAuth:PublicBaseUrl' must be an absolute HTTP or HTTPS URL.");
        }

        if (!IsValidBaseUrl(options.WebBaseUrl))
        {
            failures.Add("'OAuth:WebBaseUrl' must be an absolute HTTP or HTTPS URL.");
        }

        if (options.AccessTokenLifetimeMinutes is <= 0 or > 1440)
        {
            failures.Add("'OAuth:AccessTokenLifetimeMinutes' must be between 1 and 1440.");
        }

        if (options.RefreshTokenLifetimeDays is <= 0 or > 365)
        {
            failures.Add("'OAuth:RefreshTokenLifetimeDays' must be between 1 and 365.");
        }

        if (options.AuthorizationCodeLifetimeSeconds is < 30 or > 600)
        {
            failures.Add("'OAuth:AuthorizationCodeLifetimeSeconds' must be between 30 and 600.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }

    private static bool IsValidBaseUrl(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment);
}

internal sealed class OAuthSettings(IOptions<OAuthOptions> options) : IOAuthSettings
{
    private readonly OAuthOptions _options = options.Value;

    public string PublicBaseUrl => _options.PublicBaseUrl.Trim().TrimEnd('/');

    public string WebBaseUrl => _options.WebBaseUrl.Trim().TrimEnd('/');

    public string McpResourceUri => $"{PublicBaseUrl}/mcp";

    public TimeSpan AccessTokenLifetime => TimeSpan.FromMinutes(_options.AccessTokenLifetimeMinutes);

    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(_options.RefreshTokenLifetimeDays);

    public TimeSpan AuthorizationCodeLifetime => TimeSpan.FromSeconds(_options.AuthorizationCodeLifetimeSeconds);
}
