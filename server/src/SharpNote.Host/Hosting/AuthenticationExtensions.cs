using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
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
    private static readonly JsonWebTokenHandler JwtTokenHandler = new();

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
                })
                .AddPolicyScheme(McpAuthenticationDefaults.ApiOrMcpBearerScheme, McpAuthenticationDefaults.ApiOrMcpBearerScheme, options =>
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

                            if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                            {
                                var token = header["Bearer ".Length..].Trim();
                                if (JwtTokenHandler.CanReadToken(token))
                                {
                                    var jwt = JwtTokenHandler.ReadJsonWebToken(token);
                                    var oauthSettings = context.RequestServices.GetRequiredService<IOAuthSettings>();
                                    if (string.Equals(jwt.Issuer, oauthSettings.PublicBaseUrl, StringComparison.OrdinalIgnoreCase))
                                    {
                                        return McpAuthenticationDefaults.OAuthJwtScheme;
                                    }
                                }
                            }
                        }

                        return JwtBearerDefaults.AuthenticationScheme;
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
                )
                .AddPolicy(McpAuthenticationDefaults.MediaReadPolicy, policy =>
                    policy
                        .AddAuthenticationSchemes(McpAuthenticationDefaults.ApiOrMcpBearerScheme)
                        .RequireAuthenticatedUser()
                        .RequireAssertion(context => HasApiOrMcpScope(context.User, AuthClaims.McpReadScope))
                )
                .AddPolicy(McpAuthenticationDefaults.MediaWritePolicy, policy =>
                    policy
                        .AddAuthenticationSchemes(McpAuthenticationDefaults.ApiOrMcpBearerScheme)
                        .RequireAuthenticatedUser()
                        .RequireAssertion(context => HasApiOrMcpScope(context.User, AuthClaims.McpWriteScope))
                );
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();
            services.AddScoped<IToolScopeAccessor, HttpToolScopeAccessor>();

            return services;
        }
    }

    private static bool HasApiOrMcpScope(ClaimsPrincipal user, string requiredScope)
    {
        var isMcpIdentity =
            user.HasClaim(c => c.Type is AuthClaims.Scope or "client_id")
            || user.Identities.Any(i =>
                string.Equals(i.AuthenticationType, PersonalAccessTokenDefaults.AuthenticationScheme, StringComparison.Ordinal)
            );
        return !isMcpIdentity || user.HasClaim(AuthClaims.Scope, requiredScope);
    }

    internal static string UnauthorizedCodeFor(Exception? failure) =>
        failure switch
        {
            SecurityTokenExpiredException or SecurityTokenInvalidLifetimeException => "token_expired",
            null => "missing_token",
            _ => "invalid_token",
        };
}
