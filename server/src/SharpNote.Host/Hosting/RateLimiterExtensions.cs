using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using SharpNote.Host.Controllers;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Hosting;

internal static class RateLimiterExtensions
{
    public const string AuthPolicy = "auth";
    public const string NotebookAccessCodePolicy = "notebook-access-code";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteRateLimiter() =>
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = OnRejectedAsync;

                options.AddPolicy(AuthPolicy, FixedWindowPartition);
                options.AddPolicy(NotebookAccessCodePolicy, context =>
                    HttpMethods.IsGet(context.Request.Method)
                    && string.IsNullOrWhiteSpace(context.Request.Headers[NotebooksController.CodeHeaderName].ToString())
                        ? RateLimitPartition.GetNoLimiter("no-access-code")
                        : FixedWindowPartition(context)
                );
            });
    }

    private static RateLimitPartition<string> FixedWindowPartition(HttpContext context) =>
        RateLimitPartition.GetFixedWindowLimiter(IpPartitionKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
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
