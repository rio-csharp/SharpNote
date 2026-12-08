using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Auth;
using SharpNote.Host.Controllers;
using SharpNote.Host.ErrorHandling;
using System.Threading.RateLimiting;

namespace SharpNote.Host.Hosting;

internal static class RateLimiterExtensions
{
    public const string AuthPolicy = "auth";
    public const string NotebookAccessCodePolicy = "notebook-access-code";

    public static IServiceCollection AddSharpNoteRateLimiter(this IServiceCollection services)
        => services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = OnRejectedAsync;

            options.AddPolicy(AuthPolicy, FixedWindowPartition);
            options.AddPolicy(NotebookAccessCodePolicy, context =>
                HttpMethods.IsGet(context.Request.Method)
                    && string.IsNullOrWhiteSpace(context.Request.Headers[NotebooksController.CodeHeaderName].ToString())
                    ? RateLimitPartition.GetNoLimiter("no-access-code")
                    : FixedWindowPartition(context));
        });

    private static RateLimitPartition<string> FixedWindowPartition(HttpContext context)
        => RateLimitPartition.GetFixedWindowLimiter(
            PartitionKey(context),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) });

    private static string PartitionKey(HttpContext context)
    {
        var subject = context.User.FindFirst(AuthClaims.Subject)?.Value;

        return string.IsNullOrWhiteSpace(subject)
            ? $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}"
            : $"user:{subject}";
    }

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var logger = context.HttpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("SharpNote.Host.RateLimiting");

        logger.LogWarning(
            "Rate limit rejected {Method} {Path}. Partition={Partition}",
            context.HttpContext.Request.Method,
            context.HttpContext.Request.Path,
            PartitionKey(context.HttpContext));

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers[HeaderNames.RetryAfter] = ((int)retryAfter.TotalSeconds).ToString();
        }

        await ProblemDetailsWriting.WriteAsync(
            context.HttpContext,
            ApiProblemDetails.ForStatusCode(StatusCodes.Status429TooManyRequests, context.HttpContext));
    }
}
