using System.Text;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SharpNote.Host.HealthChecks;

namespace SharpNote.Host.Hosting;

internal static class HealthCheckExtensions
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    public const string ReadyTag = "ready";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteHealthChecks(IConfiguration configuration)
        {
            services
                .AddOptions<HealthCheckSettings>()
                .Bind(configuration.GetRequiredSection(HealthCheckSettings.SectionName))
                .Validate(settings => settings.ReadyTimeoutSeconds > 0, "'HealthChecks:ReadyTimeoutSeconds' must be positive.")
                .ValidateOnStart();

            services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag]);

            return services;
        }
    }

    extension(WebApplication app)
    {
        public WebApplication MapSharpNoteHealthChecks()
        {
            app.MapHealthChecks(LivePath, new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteStatusAsync })
                .AllowAnonymous();

            app.MapHealthChecks(
                    ReadyPath,
                    new HealthCheckOptions
                    {
                        Predicate = registration => registration.Tags.Contains(ReadyTag),
                        ResponseWriter = WriteStatusAsync,
                        ResultStatusCodes =
                        {
                            [HealthStatus.Healthy] = StatusCodes.Status200OK,
                            [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
                            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
                        },
                    }
                )
                .AllowAnonymous();

            return app;
        }
    }

    // Probes only need the status code; anything more would expose internals to an anonymous caller.
    private static async Task WriteStatusAsync(HttpContext httpContext, HealthReport report)
    {
        httpContext.Response.StatusCode =
            report.Status == HealthStatus.Healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;

        if (report.Status != HealthStatus.Healthy)
        {
            var failures = string.Join(
                "; ",
                report
                    .Entries.Where(entry => entry.Value.Status != HealthStatus.Healthy)
                    .Select(entry =>
                        $"{entry.Key}={entry.Value.Status} ({entry.Value.Description} {entry.Value.Exception?.Message})".Trim()
                    )
            );

            httpContext
                .RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("SharpNote.Host.HealthChecks")
                .LogWarning(
                    "Health check {Path} reported {Status} in {ElapsedMs} ms: {Failures}",
                    httpContext.Request.Path,
                    report.Status,
                    report.TotalDuration.TotalMilliseconds,
                    failures
                );
        }

        httpContext.Response.ContentType = "text/plain; charset=utf-8";
        await httpContext.Response.WriteAsync(report.Status.ToString(), Encoding.UTF8, httpContext.RequestAborted);
    }
}
