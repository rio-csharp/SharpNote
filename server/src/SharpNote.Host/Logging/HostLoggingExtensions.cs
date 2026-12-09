using Serilog;
using Serilog.Enrichers.Span;
using Serilog.Events;

namespace SharpNote.Host.Logging;

internal static class HostLoggingExtensions
{
    public static WebApplicationBuilder AddHostLogging(this WebApplicationBuilder builder)
    {
        builder.Host.UseSerilog(
            (context, services, configuration) =>
                configuration
                    .ReadFrom.Configuration(context.Configuration)
                    .ReadFrom.Services(services)
                    .Enrich.FromLogContext()
                    .Enrich.WithSpan()
                    .Enrich.WithProperty("Application", "SharpNote")
        );

        return builder;
    }

    public static WebApplication UseHostRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";

            options.GetLevel = (httpContext, _, exception) =>
            {
                if (exception is not null)
                {
                    return LogEventLevel.Error;
                }

                return httpContext.Response.StatusCode switch
                {
                    499 => LogEventLevel.Debug,
                    >= StatusCodes.Status500InternalServerError => LogEventLevel.Error,
                    >= StatusCodes.Status400BadRequest => LogEventLevel.Warning,
                    _ => LogEventLevel.Information,
                };
            };

            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                diagnosticContext.Set("RequestHost", httpContext.Request.Host.Value);
                diagnosticContext.Set("RequestScheme", httpContext.Request.Scheme);
                diagnosticContext.Set("RemoteIpAddress", httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
                diagnosticContext.Set("UserAgent", httpContext.Request.Headers.UserAgent.ToString());
            };
        });

        return app;
    }
}
