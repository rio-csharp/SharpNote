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
using System.Diagnostics;
using System.Text;

namespace SharpNote.Host.Hosting;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNote(IConfiguration configuration, IHostEnvironment environment)
        {
            // Deny by default: every action needs [AllowAnonymous] to be public.
            services.AddControllers(options => options.Filters.Add(new AuthorizeFilter()));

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

            services.AddSharpNoteForwardedHeaders(configuration);
            services.AddSharpNoteRateLimiter();
            services.AddSharpNoteHealthChecks(configuration);

            services.AddOptions<JwtOptions>()
                .Bind(configuration.GetRequiredSection(JwtOptions.SectionName))
                .Validate(options => !string.IsNullOrWhiteSpace(options.Issuer), "'Jwt:Issuer' is required.")
                .Validate(options => !string.IsNullOrWhiteSpace(options.Audience), "'Jwt:Audience' is required.")
                .Validate(
                    options => Encoding.UTF8.GetByteCount(options.SigningKey) >= JwtOptions.MinimumSigningKeyLength,
                    $"'Jwt:SigningKey' must be at least {JwtOptions.MinimumSigningKeyLength} bytes long.")
                .Validate(options => options.AccessTokenLifetimeMinutes > 0, "'Jwt:AccessTokenLifetimeMinutes' must be positive.")
                .ValidateOnStart();

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<JwtOptions>>((options, jwt) =>
                {
                    options.MapInboundClaims = false;
                    options.TokenValidationParameters = JwtValidation.CreateParameters(jwt.Value);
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

            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();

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
