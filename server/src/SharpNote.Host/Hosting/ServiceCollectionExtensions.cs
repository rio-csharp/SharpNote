using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using SharpNote.Application;
using SharpNote.Application.Common;
using SharpNote.Host.ErrorHandling;
using SharpNote.Infrastructure;
using SharpNote.Infrastructure.Auth;
using System.Diagnostics;

namespace SharpNote.Host.Hosting;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNote(IConfiguration configuration, IHostEnvironment environment)
        {
            services.AddControllers();

            services.Configure<ApiBehaviorOptions>(options =>
                options.InvalidModelStateResponseFactory = context =>
                    new BadRequestObjectResult(ApiProblemDetails.ForError(ModelStateErrors.ToValidationError(context.ModelState), context.HttpContext))
                    {
                        ContentTypes = { "application/problem+json" },
                    });

            services.AddProblemDetails(options =>
                options.CustomizeProblemDetails = context =>
                    context.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.Id ?? context.HttpContext.TraceIdentifier));

            services.AddExceptionHandler<GlobalExceptionHandler>();

            var jwtOptions = configuration.GetRequiredSection(JwtOptions.SectionName).Get<JwtOptions>()
                ?? throw new InvalidOperationException($"The configuration section '{JwtOptions.SectionName}' is missing.");
            jwtOptions.Validate();

            services.AddSingleton(jwtOptions);
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.MapInboundClaims = false;
                    options.TokenValidationParameters = JwtValidation.CreateParameters(jwtOptions);
                    options.Events = new JwtBearerEvents
                    {
                        OnChallenge = async context =>
                        {
                            context.HandleResponse();
                            context.HttpContext.Response.Headers[HeaderNames.WWWAuthenticate] = JwtBearerDefaults.AuthenticationScheme;

                            await ProblemDetailsWriting.WriteAsync(
                                context.HttpContext,
                                ApiProblemDetails.ForUnauthorized(UnauthorizedCodeFor(context.AuthenticateFailure), context.HttpContext));
                        },
                        OnForbidden = async context =>
                            await ProblemDetailsWriting.WriteAsync(
                                context.HttpContext,
                                ApiProblemDetails.ForStatusCode(StatusCodes.Status403Forbidden, context.HttpContext)),
                    };
                });
            services.AddAuthorization();

            services.AddSharpNoteApplication();
            services.AddSharpNoteInfrastructure(configuration);

            return services;
        }
    }

    private static string UnauthorizedCodeFor(Exception? failure) => failure switch
    {
        SecurityTokenExpiredException or SecurityTokenInvalidLifetimeException => "token_expired",
        null => "missing_token",
        _ => "invalid_token",
    };
}
