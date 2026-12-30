using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Auth;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Hosting;

internal sealed class RateLimitingSettings
{
    public const string SectionName = "RateLimiting";

    public int AuthPermitLimit { get; set; } = 20;

    public int AuthWindowSeconds { get; set; } = 60;

    public int AiPermitLimit { get; set; } = 20;

    public int AiWindowSeconds { get; set; } = 60;

    public int MediaUploadPermitLimit { get; set; } = 30;

    public int MediaUploadWindowSeconds { get; set; } = 60;

    public int McpPermitLimit { get; set; } = 240;

    public int McpWindowSeconds { get; set; } = 60;
}

internal static class RateLimiterExtensions
{
    public const string AuthPolicy = "auth";
    public const string AiPolicy = "ai";
    public const string MediaUploadPolicy = "media-upload";
    public const string McpPolicy = "mcp";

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
                        && settings.AiPermitLimit > 0
                        && settings.AiWindowSeconds > 0
                        && settings.MediaUploadPermitLimit > 0
                        && settings.MediaUploadWindowSeconds > 0
                        && settings.McpPermitLimit > 0
                        && settings.McpWindowSeconds > 0,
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
                            RateLimitPartition.GetFixedWindowLimiter(IpPartitionKey(context), _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = settings.AuthPermitLimit,
                                Window = TimeSpan.FromSeconds(settings.AuthWindowSeconds),
                            })
                        );

                        options.AddPolicy(AiPolicy, context =>
                            RateLimitPartition.GetFixedWindowLimiter(UserOrIpPartitionKey(context), _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = settings.AiPermitLimit,
                                Window = TimeSpan.FromSeconds(settings.AiWindowSeconds),
                            })
                        );

                        options.AddPolicy(MediaUploadPolicy, context =>
                            RateLimitPartition.GetFixedWindowLimiter(UserOrIpPartitionKey(context), _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = settings.MediaUploadPermitLimit,
                                Window = TimeSpan.FromSeconds(settings.MediaUploadWindowSeconds),
                            })
                        );

                        options.AddPolicy(McpPolicy, context =>
                            RateLimitPartition.GetFixedWindowLimiter(UserOrIpPartitionKey(context), _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = settings.McpPermitLimit,
                                Window = TimeSpan.FromSeconds(settings.McpWindowSeconds),
                            })
                        );
                    }
                );

            return services;
        }
    }

    private static string IpPartitionKey(HttpContext context) => $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";

    private static string UserOrIpPartitionKey(HttpContext context)
    {
        var subject = context.User.FindFirst(AuthClaims.Subject)?.Value;
        return string.IsNullOrWhiteSpace(subject) ? IpPartitionKey(context) : $"user:{subject}";
    }

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("SharpNote.Host.RateLimiting");

        logger.LogWarning(
            "Rate limit rejected {Method} {Path}. Partition={Partition}",
            context.HttpContext.Request.Method,
            context.HttpContext.Request.Path,
            UserOrIpPartitionKey(context.HttpContext)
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
