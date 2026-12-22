using SharpNote.Application;
using SharpNote.Host.Mcp;
using SharpNote.Infrastructure;

namespace SharpNote.Host.Hosting;

internal static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNote(IConfiguration configuration, IHostEnvironment environment)
        {
            var allowedHosts = configuration["AllowedHosts"];
            if (!environment.IsDevelopment() && (string.IsNullOrWhiteSpace(allowedHosts) || allowedHosts.Trim() == "*"))
            {
                throw new InvalidOperationException("'AllowedHosts' must be configured to specific hosts outside Development.");
            }

            services.AddSharpNoteMvc();
            services.AddSharpNoteForwardedHeaders(configuration);
            services.AddSharpNoteCors(configuration, environment);
            services.AddSharpNoteSecurityHeaders(configuration);
            services.AddSharpNoteResponseCompression();
            services.AddSharpNoteRateLimiter(configuration);
            services.AddSharpNoteHealthChecks(configuration);
            services.Configure<MediaWorkerOptions>(configuration.GetSection(MediaWorkerOptions.SectionName));
            services.AddSharpNoteAuthentication();
            services.AddSharpNoteMcp();

            services.AddSharpNoteApplication();
            services.AddSharpNoteInfrastructure(configuration);

            return services;
        }
    }
}
