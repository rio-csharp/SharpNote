using Microsoft.Net.Http.Headers;

namespace SharpNote.Host.Hosting;

internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext httpContext)
    {
        var path = httpContext.Request.Path;
        var isApiOrHealth =
            path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase);

        httpContext.Response.OnStarting(() =>
        {
            var headers = httpContext.Response.Headers;
            headers.TryAdd(HeaderNames.XContentTypeOptions, "nosniff");
            headers.TryAdd("Referrer-Policy", "no-referrer");
            headers.TryAdd(HeaderNames.XFrameOptions, "DENY");

            if (!path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase))
            {
                headers.TryAdd(HeaderNames.ContentSecurityPolicy, "default-src 'none'; frame-ancestors 'none'");
            }

            if (isApiOrHealth)
            {
                headers[HeaderNames.CacheControl] = "no-store";
            }

            return Task.CompletedTask;
        });

        await next(httpContext);
    }
}
