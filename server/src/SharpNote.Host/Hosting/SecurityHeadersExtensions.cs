using Microsoft.Extensions.Options;

namespace SharpNote.Host.Hosting;

internal readonly record struct ConfiguredPrefixList(string? RawValue, bool HasChildren, string[] Values)
{
    public static ConfiguredPrefixList Empty { get; } = new(null, false, []);

    public static ConfiguredPrefixList FromSection(IConfigurationSection section)
    {
        var rawValue = section.Value;
        var hasChildren = section.GetChildren().Any();
        var values = rawValue is { Length: > 0 } && !hasChildren ? rawValue.Split(',', StringSplitOptions.TrimEntries) : [];
        return new ConfiguredPrefixList(rawValue, hasChildren, values);
    }
}

internal sealed class SecurityHeadersOptions
{
    public const string SectionName = "SecurityHeaders";

    public string ContentSecurityPolicy { get; set; } = string.Empty;

    internal ConfiguredPrefixList CspExcluded { get; set; } = ConfiguredPrefixList.Empty;

    internal ConfiguredPrefixList NoStore { get; set; } = ConfiguredPrefixList.Empty;

    public string[] CspExcludedPrefixes => CspExcluded.Values;

    public string[] NoStorePrefixes => NoStore.Values;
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
            options.CspExcluded,
            failures
        );

        ValidatePrefixes(
            $"{SecurityHeadersOptions.SectionName}:{nameof(SecurityHeadersOptions.NoStorePrefixes)}",
            options.NoStore,
            failures
        );

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }

    private static void ValidatePrefixes(string path, ConfiguredPrefixList prefixes, List<string> failures)
    {
        if (prefixes.RawValue is null || prefixes.HasChildren)
        {
            failures.Add($"'{path}' must be a comma-separated list of path prefixes; use an empty string for none.");
            return;
        }

        if (
            prefixes.Values.Any(prefix =>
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
                    options.CspExcluded = ConfiguredPrefixList.FromSection(section.GetSection(nameof(options.CspExcludedPrefixes)));
                    options.NoStore = ConfiguredPrefixList.FromSection(section.GetSection(nameof(options.NoStorePrefixes)));
                })
                .ValidateOnStart();

            services.AddSingleton<IValidateOptions<SecurityHeadersOptions>, SecurityHeadersOptionsValidator>();

            return services;
        }
    }

    extension(WebApplication app)
    {
        public WebApplication UseSharpNoteSecurityHeaders()
        {
            app.UseMiddleware<SecurityHeadersMiddleware>();
            return app;
        }
    }
}
