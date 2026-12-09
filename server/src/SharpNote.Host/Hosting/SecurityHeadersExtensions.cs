using Microsoft.Extensions.Options;

namespace SharpNote.Host.Hosting;

internal sealed class SecurityHeadersOptions
{
    public const string SectionName = "SecurityHeaders";

    public string ContentSecurityPolicy { get; set; } = string.Empty;

    public string[] CspExcludedPrefixes { get; internal set; } = [];

    public string[] NoStorePrefixes { get; internal set; } = [];

    internal string? CspExcludedPrefixesRaw { get; set; }

    internal bool CspExcludedPrefixesHasChildren { get; set; }

    internal string? NoStorePrefixesRaw { get; set; }

    internal bool NoStorePrefixesHasChildren { get; set; }
}

internal sealed class SecurityHeadersOptionsValidator : IValidateOptions<SecurityHeadersOptions>
{
    public ValidateOptionsResult Validate(string? name, SecurityHeadersOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ContentSecurityPolicy) || !options.ContentSecurityPolicy.All(c => c is >= ' ' and <= '~'))
        {
            failures.Add("SecurityHeaders:ContentSecurityPolicy must be a nonempty printable ASCII header value.");
        }

        ValidatePrefixes(
            $"{SecurityHeadersOptions.SectionName}:{nameof(SecurityHeadersOptions.CspExcludedPrefixes)}",
            options.CspExcludedPrefixesRaw,
            options.CspExcludedPrefixesHasChildren,
            options.CspExcludedPrefixes,
            failures
        );

        ValidatePrefixes(
            $"{SecurityHeadersOptions.SectionName}:{nameof(SecurityHeadersOptions.NoStorePrefixes)}",
            options.NoStorePrefixesRaw,
            options.NoStorePrefixesHasChildren,
            options.NoStorePrefixes,
            failures
        );

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }

    private static void ValidatePrefixes(string path, string? rawValue, bool hasChildren, string[] parsed, List<string> failures)
    {
        if (rawValue is null || hasChildren)
        {
            failures.Add($"'{path}' must be a comma-separated list of path prefixes; use an empty string for none.");
            return;
        }

        if (
            parsed.Any(prefix =>
                !prefix.StartsWith('/') || prefix.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '?' or '#' or '\\')
            )
        )
        {
            failures.Add($"'{path}' must contain absolute path prefixes without whitespace, query strings or fragments.");
        }
    }
}

internal static class SecurityHeadersExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteSecurityHeaders(IConfiguration configuration)
        {
            var section = configuration.GetRequiredSection(SecurityHeadersOptions.SectionName);
            services
                .AddOptions<SecurityHeadersOptions>()
                .Configure(options =>
                {
                    options.ContentSecurityPolicy = section[nameof(options.ContentSecurityPolicy)] ?? string.Empty;

                    var cspSection = section.GetSection(nameof(options.CspExcludedPrefixes));
                    options.CspExcludedPrefixesRaw = cspSection.Value;
                    options.CspExcludedPrefixesHasChildren = cspSection.GetChildren().Any();
                    options.CspExcludedPrefixes = ParsePrefixes(options.CspExcludedPrefixesRaw, options.CspExcludedPrefixesHasChildren);

                    var noStoreSection = section.GetSection(nameof(options.NoStorePrefixes));
                    options.NoStorePrefixesRaw = noStoreSection.Value;
                    options.NoStorePrefixesHasChildren = noStoreSection.GetChildren().Any();
                    options.NoStorePrefixes = ParsePrefixes(options.NoStorePrefixesRaw, options.NoStorePrefixesHasChildren);
                })
                .ValidateOnStart();

            services.AddSingleton<IValidateOptions<SecurityHeadersOptions>, SecurityHeadersOptionsValidator>();

            return services;
        }
    }

    private static string[] ParsePrefixes(string? rawValue, bool hasChildren) =>
        rawValue is { Length: > 0 } && !hasChildren ? rawValue.Split(',', StringSplitOptions.TrimEntries) : [];

    extension(WebApplication app)
    {
        public WebApplication UseSharpNoteSecurityHeaders()
        {
            app.UseMiddleware<SecurityHeadersMiddleware>();
            return app;
        }
    }
}
