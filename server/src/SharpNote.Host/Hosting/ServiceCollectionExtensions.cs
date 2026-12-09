using System.Diagnostics;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using SharpNote.Application;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Host.Authentication;
using SharpNote.Host.ErrorHandling;
using SharpNote.Infrastructure;
using SharpNote.Infrastructure.Auth;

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

            // Deny by default: every action needs [AllowAnonymous] to be public.
            services.AddControllers(options => options.Filters.Add(new AuthorizeFilter()));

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

            services.AddExceptionHandler<GlobalExceptionHandler>();

            services.AddSharpNoteForwardedHeaders(configuration);
            services.AddSharpNoteCors(configuration, environment);
            services.AddSharpNoteRateLimiter();
            services.AddSharpNoteHealthChecks(configuration);

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
            services
                .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IJwtValidationParametersProvider>(
                    (options, validationParameters) =>
                    {
                        options.MapInboundClaims = false;
                        options.TokenValidationParameters = validationParameters.CreateParameters();
                        options.Events = new JwtBearerEvents
                        {
                            OnChallenge = async context =>
                            {
                                context.HandleResponse();
                                context.HttpContext.Response.Headers[HeaderNames.WWWAuthenticate] = JwtBearerDefaults.AuthenticationScheme;

                                await ProblemDetailsWriting.WriteAsync(
                                    context.HttpContext,
                                    ApiProblemDetails.ForUnauthorized(UnauthorizedCodeFor(context.AuthenticateFailure), context.HttpContext)
                                );
                            },
                            OnForbidden = async context =>
                                await ProblemDetailsWriting.WriteAsync(
                                    context.HttpContext,
                                    ApiProblemDetails.ForStatusCode(StatusCodes.Status403Forbidden, context.HttpContext)
                                ),
                        };
                    }
                );

            services.AddAuthorization();

            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();

            services.AddSharpNoteApplication();
            services.AddSharpNoteInfrastructure(configuration);

            return services;
        }
    }

    private static string UnauthorizedCodeFor(Exception? failure) =>
        failure switch
        {
            SecurityTokenExpiredException or SecurityTokenInvalidLifetimeException => "token_expired",
            null => "missing_token",
            _ => "invalid_token",
        };
}
