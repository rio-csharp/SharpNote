using System.Text.Json.Serialization;
using SharpNote.Application;
using SharpNote.Host.ErrorHandling;
using SharpNote.Infrastructure;

namespace SharpNote.Host.Hosting;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNote(IConfiguration configuration, IHostEnvironment environment)
        {
            services.AddControllers(options => options.Filters.Add<ResultStatusCodeFilter>())
                .AddJsonOptions(options =>
                    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
            services.AddOpenApi();

            services.AddProblemDetails();
            services.AddExceptionHandler<GlobalExceptionHandler>();

            services.AddSharpNoteApplication();
            services.AddSharpNoteInfrastructure(configuration);

            return services;
        }
    }
}
