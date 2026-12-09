using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Host.Authentication;
using SharpNote.Host.ErrorHandling;
using SharpNote.Infrastructure.Auth;

namespace SharpNote.Host.Hosting;

internal static class AuthenticationExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteAuthentication()
        {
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

                                var writer = context.HttpContext.RequestServices.GetRequiredService<IProblemResponseWriter>();
                                await writer.WriteAsync(
                                    context.HttpContext,
                                    ApiProblemDetails.ForUnauthorized(UnauthorizedCodeFor(context.AuthenticateFailure), context.HttpContext)
                                );
                            },
                            OnForbidden = async context =>
                            {
                                var writer = context.HttpContext.RequestServices.GetRequiredService<IProblemResponseWriter>();
                                await writer.WriteAsync(
                                    context.HttpContext,
                                    ApiProblemDetails.ForStatusCode(StatusCodes.Status403Forbidden, context.HttpContext)
                                );
                            },
                        };
                    }
                );

            services.AddAuthorization();
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();

            return services;
        }
    }

    internal static string UnauthorizedCodeFor(Exception? failure) =>
        failure switch
        {
            SecurityTokenExpiredException or SecurityTokenInvalidLifetimeException => "token_expired",
            null => "missing_token",
            _ => "invalid_token",
        };
}
