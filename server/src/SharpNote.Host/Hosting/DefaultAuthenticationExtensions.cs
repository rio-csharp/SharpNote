namespace SharpNote.Host.Hosting;

internal static class DefaultAuthenticationExtensions
{
    extension(WebApplication app)
    {
        public WebApplication UseSharpNoteDefaultAuthentication()
        {
            app.UseMiddleware<DefaultAuthenticationMiddleware>();

            return app;
        }
    }
}
