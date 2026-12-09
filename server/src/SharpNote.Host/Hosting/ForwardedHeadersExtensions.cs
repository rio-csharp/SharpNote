using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace SharpNote.Host.Hosting;

internal sealed class ForwardedHeadersSettings
{
    public const string SectionName = "ForwardedHeaders";

    // Empty would trust every peer, so loopback is the safe default; deployments must add the proxy ranges.
    public string[] KnownNetworks { get; set; } = ["127.0.0.0/8", "::1/128"];

    public int ForwardLimit { get; set; } = 1;
}

internal static class ForwardedHeadersExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteForwardedHeaders(IConfiguration configuration)
        {
            services
                .AddOptions<ForwardedHeadersSettings>()
                .Bind(configuration.GetRequiredSection(ForwardedHeadersSettings.SectionName))
                .Validate(settings => settings.ForwardLimit > 0, "ForwardedHeaders:ForwardLimit must be greater than zero.")
                .Validate(
                    settings => settings.KnownNetworks is { Length: > 0 },
                    "ForwardedHeaders:KnownNetworks must contain at least one CIDR range."
                )
                .Validate(
                    settings => settings.KnownNetworks.All(network => IPNetwork.TryParse(network, out _)),
                    "ForwardedHeaders:KnownNetworks entries must be valid CIDR ranges (e.g. \"10.0.0.0/8\")."
                )
                .ValidateOnStart();

            services
                .AddOptions<ForwardedHeadersOptions>()
                .Configure<IOptions<ForwardedHeadersSettings>>(
                    (options, settingsAccessor) =>
                    {
                        var settings = settingsAccessor.Value;

                        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                        options.ForwardLimit = settings.ForwardLimit;
                        options.KnownIPNetworks.Clear();
                        options.KnownProxies.Clear();

                        foreach (var network in settings.KnownNetworks)
                        {
                            options.KnownIPNetworks.Add(IPNetwork.Parse(network));
                        }
                    }
                );

            return services;
        }
    }

    extension(WebApplication app)
    {
        public WebApplication UseSharpNoteForwardedHeaders()
        {
            app.UseForwardedHeaders();

            var settings = app.Services.GetRequiredService<IOptions<ForwardedHeadersSettings>>().Value;
            if (app.Environment.IsProduction() && settings.KnownNetworks.All(IsLoopbackNetwork))
            {
                app.Logger.LogWarning(
                    "ForwardedHeaders:KnownNetworks trusts only loopback. Client IPs will resolve to the proxy address, "
                        + "collapsing IP-partitioned rate limits into one shared bucket. Configure the proxy's egress ranges."
                );
            }

            return app;
        }
    }

    private static bool IsLoopbackNetwork(string network) =>
        IPNetwork.TryParse(network, out var parsed) && IPAddress.IsLoopback(parsed.BaseAddress);
}
