using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Hosting;

internal sealed class RateLimitingSettings
{
    public const string SectionName = "RateLimiting";

    public int AuthPermitLimit { get; set; } = 10;

    public int AuthWindowSeconds { get; set; } = 60;

    public int NotebookAccessCodePermitLimit { get; set; } = 10;

    public int NotebookAccessCodeWindowSeconds { get; set; } = 60;
}

internal static class RateLimiterExtensions
{
    public const string AuthPolicy = "auth";
    public const string NotebookAccessCodePolicy = "notebook-access-code";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteRateLimiter(IConfiguration configuration)
        {
            services
                .AddOptions<RateLimitingSettings>()
                .Bind(configuration.GetSection(RateLimitingSettings.SectionName))
                .Validate(
                    settings =>
                        settings.AuthPermitLimit > 0
                        && settings.AuthWindowSeconds > 0
                        && settings.NotebookAccessCodePermitLimit > 0
                        && settings.NotebookAccessCodeWindowSeconds > 0,
                    "RateLimiting permit limits and window durations must be positive."
                )
                .ValidateOnStart();

            services.AddRateLimiter();
            services
                .AddOptions<RateLimiterOptions>()
                .Configure<IOptions<RateLimitingSettings>>(
                    (options, settingsAccessor) =>
                    {
                        var settings = settingsAccessor.Value;
                        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                        options.OnRejected = OnRejectedAsync;

                        options.AddPolicy(AuthPolicy, context =>
                            FixedWindowPartition(context, settings.AuthPermitLimit, TimeSpan.FromSeconds(settings.AuthWindowSeconds))
                        );

                        options.AddPolicy(NotebookAccessCodePolicy, context =>
                            HttpMethods.IsGet(context.Request.Method)
                            && string.IsNullOrWhiteSpace(context.Request.Headers[SharpNoteHeaders.NotebookAccessCode].ToString())
                                ? RateLimitPartition.GetNoLimiter("no-access-code")
                                : FixedWindowPartition(
                                    context,
                                    settings.NotebookAccessCodePermitLimit,
                                    TimeSpan.FromSeconds(settings.NotebookAccessCodeWindowSeconds)
                                )
                        );
                    }
                );

            return services;
        }
    }

    private static RateLimitPartition<string> FixedWindowPartition(HttpContext context, int permitLimit, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(IpPartitionKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,
        });

    private static string IpPartitionKey(HttpContext context) => $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("SharpNote.Host.RateLimiting");

        logger.LogWarning(
            "Rate limit rejected {Method} {Path}. Partition={Partition}",
            context.HttpContext.Request.Method,
            context.HttpContext.Request.Path,
            IpPartitionKey(context.HttpContext)
        );

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            context.HttpContext.Response.Headers[HeaderNames.RetryAfter] = seconds.ToString(CultureInfo.InvariantCulture);
        }

        var writer = context.HttpContext.RequestServices.GetRequiredService<IProblemResponseWriter>();
        await writer.WriteAsync(
            context.HttpContext,
            ApiProblemDetails.ForStatusCode(StatusCodes.Status429TooManyRequests, context.HttpContext)
        );
    }
}
