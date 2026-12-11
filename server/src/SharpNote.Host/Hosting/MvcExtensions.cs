using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using SharpNote.Domain.Identity;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Hosting;

internal static class MvcExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteMvc()
        {
            var tokenScopeConverter = new JsonStringEnumConverter<PersonalAccessTokenScope>(
                JsonNamingPolicy.CamelCase,
                allowIntegerValues: false
            );
            services
                .AddControllers(options => options.Filters.Add(new AuthorizeFilter()))
                .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(tokenScopeConverter));
            services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(tokenScopeConverter));

            services.Configure<ApiBehaviorOptions>(options =>
                options.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(
                    ApiProblemDetails.ForError(ModelStateErrors.ToValidationError(context.ModelState), context.HttpContext)
                )
                {
                    ContentTypes = { "application/problem+json" },
                }
            );

            services.AddProblemDetails(options =>
                options.CustomizeProblemDetails = context =>
                    context.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.Id ?? context.HttpContext.TraceIdentifier)
            );

            services.AddSingleton<IProblemResponseWriter, ProblemResponseWriter>();
            services.AddExceptionHandler<GlobalExceptionHandler>();

            return services;
        }
    }
}
