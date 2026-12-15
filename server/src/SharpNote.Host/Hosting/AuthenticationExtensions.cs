using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.Tools;
using SharpNote.Host.Authentication;
using SharpNote.Host.ErrorHandling;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.OAuth;

namespace SharpNote.Host.Hosting;

internal static class AuthenticationExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteAuthentication()
        {
            services
                .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer()
                .AddJwtBearer(McpAuthenticationDefaults.OAuthJwtScheme)
                .AddScheme<AuthenticationSchemeOptions, PersonalAccessTokenAuthenticationHandler>(
                    PersonalAccessTokenDefaults.AuthenticationScheme,
                    null
                )
                .AddPolicyScheme(McpAuthenticationDefaults.McpBearerScheme, McpAuthenticationDefaults.McpBearerScheme, options =>
                {
                    options.ForwardDefaultSelector = context =>
                    {
                        if (context.Request.Headers.TryGetValue(HeaderNames.Authorization, out var values))
                        {
                            var header = values.ToString();
                            if (header.StartsWith("Bearer sn_pat_", StringComparison.OrdinalIgnoreCase))
                            {
                                return PersonalAccessTokenDefaults.AuthenticationScheme;
                            }
                        }

                        return McpAuthenticationDefaults.OAuthJwtScheme;
                    };
                });

            services
                .AddOptions<JwtBearerOptions>(McpAuthenticationDefaults.OAuthJwtScheme)
                .Configure<IOAuthJwtValidationParametersProvider, IOAuthSettings>(
                    (options, validationParameters, oauthSettings) =>
                    {
                        options.MapInboundClaims = false;
                        options.TokenValidationParameters = validationParameters.CreateParameters();
                        options.Events = new JwtBearerEvents
                        {
                            OnChallenge = async context =>
                            {
                                context.HandleResponse();
                                context.HttpContext.Response.Headers[HeaderNames.WWWAuthenticate] =
                                    $"Bearer resource_metadata=\"{oauthSettings.PublicBaseUrl}/.well-known/oauth-protected-resource\"";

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

            services
                .AddAuthorizationBuilder()
                .AddPolicy(McpAuthenticationDefaults.ReadPolicy, policy =>
                    policy
                        .AddAuthenticationSchemes(McpAuthenticationDefaults.McpBearerScheme)
                        .RequireAuthenticatedUser()
                        .RequireClaim(AuthClaims.Scope, AuthClaims.McpReadScope)
                )
                .AddPolicy(McpAuthenticationDefaults.WritePolicy, policy =>
                    policy
                        .AddAuthenticationSchemes(McpAuthenticationDefaults.McpBearerScheme)
                        .RequireAuthenticatedUser()
                        .RequireClaim(AuthClaims.Scope, AuthClaims.McpWriteScope)
                );
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();
            services.AddScoped<IToolScopeAccessor, HttpToolScopeAccessor>();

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
