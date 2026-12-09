namespace SharpNote.Host.Hosting;

internal static class SecurityHeadersExtensions
{
    extension(WebApplication app)
    {
        public WebApplication UseSharpNoteSecurityHeaders()
        {
            app.UseMiddleware<SecurityHeadersMiddleware>();

            return app;
        }
    }
}
