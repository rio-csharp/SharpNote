using Microsoft.Extensions.Options;

namespace SharpNote.Host.Hosting;

internal sealed class CorsSettings
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; set; } = [];
}

internal static class CorsExtensions
{
    public const string McpPolicy = "Mcp";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteCors(IConfiguration configuration, IHostEnvironment environment)
        {
            services
                .AddOptions<CorsSettings>()
                .Bind(configuration.GetRequiredSection(CorsSettings.SectionName))
                .Validate(
                    settings => settings.AllowedOrigins is not null && settings.AllowedOrigins.All(IsValidOrigin),
                    "Cors:AllowedOrigins entries must be valid http/https origins without a path or query."
                )
                .Validate(
                    settings => environment.IsDevelopment() || settings.AllowedOrigins is { Length: > 0 },
                    "Cors:AllowedOrigins must contain at least one origin outside Development."
                )
                .ValidateOnStart();

            services.AddCors();
            services
                .AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
                .Configure<IOptions<CorsSettings>>(
                    (options, settingsAccessor) =>
                    {
                        var origins = settingsAccessor.Value.AllowedOrigins;
                        options.AddPolicy(McpPolicy, policy =>
                            policy
                                .WithOrigins(origins)
                                .WithMethods("POST")
                                .WithHeaders(
                                    "Authorization",
                                    "Content-Type",
                                    "Accept",
                                    "Mcp-Session-Id",
                                    "MCP-Protocol-Version",
                                    "Last-Event-ID",
                                    "Mcp-Method",
                                    "Mcp-Name"
                                )
                                .WithExposedHeaders("Mcp-Session-Id", "MCP-Protocol-Version", "WWW-Authenticate")
                        );
                        options.AddDefaultPolicy(policy =>
                        {
                            if (origins.Length > 0)
                            {
                                policy.WithOrigins(origins);
                            }

                            policy
                                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
                                .WithHeaders("Authorization", "Content-Type", SharpNoteHeaders.NotebookAccessCode);
                        });
                    }
                );

            return services;
        }
    }

    private static bool IsValidOrigin(string? origin) =>
        !string.IsNullOrWhiteSpace(origin)
        && Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.AbsolutePath == "/"
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment)
        && !origin.EndsWith('/');
}
