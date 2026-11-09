using SharpNote.Host.Logging;

namespace SharpNote.Host.Hosting;

public static class ApplicationBuilderExtensions
{
    extension(WebApplication app)
    {
        public WebApplication UseSharpNotePipeline()
        {
            app.UseHostRequestLogging();
            app.UseExceptionHandler();
            app.UseAuthentication();
            app.UseAuthorization();

            return app;
        }
    }
}
