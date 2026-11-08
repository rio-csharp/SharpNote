using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application;
using SharpNote.Application.Common;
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

            services.Configure<ApiBehaviorOptions>(options =>
                options.InvalidModelStateResponseFactory = context =>
                    new BadRequestObjectResult(
                        Result.Failure<object>(ModelStateErrors.ToValidationError(context.ModelState))));

            services.AddProblemDetails();
            services.AddExceptionHandler<GlobalExceptionHandler>();

            services.AddSharpNoteApplication();
            services.AddSharpNoteInfrastructure(configuration);

            return services;
        }
    }
}
