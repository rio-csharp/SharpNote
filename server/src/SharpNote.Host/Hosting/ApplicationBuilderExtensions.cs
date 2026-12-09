using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Logging;

namespace SharpNote.Host.Hosting;

public static class ApplicationBuilderExtensions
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

            app.UseStatusCodePages(async context =>
                await ProblemDetailsWriting.WriteAsync(
                    context.HttpContext,
                    ApiProblemDetails.ForStatusCode(context.HttpContext.Response.StatusCode, context.HttpContext)
                )
            );

            app.UseCors();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseMiddleware<DefaultAuthenticationMiddleware>();
            app.UseRateLimiter();

            return app;
        }
    }
}
