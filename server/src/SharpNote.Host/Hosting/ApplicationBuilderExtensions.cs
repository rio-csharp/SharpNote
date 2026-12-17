using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Logging;

namespace SharpNote.Host.Hosting;

internal static class ApplicationBuilderExtensions
{
    extension(WebApplication app)
    {
        public WebApplication UseSharpNoteHealthChecks()
        {
            app.MapSharpNoteHealthChecks();

            return app;
        }

        public WebApplication UseSharpNotePipeline()
        {
            // Must precede anything that reads RemoteIpAddress: rate limiting partitions and request logs.
            app.UseSharpNoteForwardedHeaders();
            app.UseHostRequestLogging();
            app.UseExceptionHandler();
            app.UseSharpNoteSecurityHeaders();
            app.UseResponseCompression();

            app.UseStatusCodePages(async context =>
            {
                var writer = context.HttpContext.RequestServices.GetRequiredService<IProblemResponseWriter>();
                await writer.WriteAsync(
                    context.HttpContext,
                    ApiProblemDetails.ForStatusCode(context.HttpContext.Response.StatusCode, context.HttpContext)
                );
            });

            app.UseCors();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseSharpNoteDefaultAuthentication();
            app.UseRateLimiter();

            return app;
        }
    }
}
