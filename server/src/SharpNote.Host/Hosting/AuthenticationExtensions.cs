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
            services.AddBearerSchemes();
            services.AddMcpAuthorizationPolicies();
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();
            services.AddScoped<IToolScopeAccessor, HttpToolScopeAccessor>();

            return services;
        }

        private void AddBearerSchemes()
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
                    options.ForwardDefaultSelector = SelectMcpScheme
                )
                .AddPolicyScheme(McpAuthenticationDefaults.ApiOrMcpBearerScheme, McpAuthenticationDefaults.ApiOrMcpBearerScheme, options =>
                    options.ForwardDefaultSelector = SelectApiOrMcpScheme
                );

            services
                .AddOptions<JwtBearerOptions>(McpAuthenticationDefaults.OAuthJwtScheme)
                .Configure<IOAuthJwtValidationParametersProvider, IOAuthSettings>(
                    (options, validationParameters, oauthSettings) =>
                        ConfigureJwtBearer(
                            options,
                            validationParameters.CreateParameters(),
                            McpAuthenticationDefaults.ProtectedResourceAuthenticateHeader(oauthSettings.PublicBaseUrl)
                        )
                );

            services
                .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IJwtValidationParametersProvider>(
                    (options, validationParameters) =>
                        ConfigureJwtBearer(options, validationParameters.CreateParameters(), JwtBearerDefaults.AuthenticationScheme)
                );
        }

        private void AddMcpAuthorizationPolicies()
        {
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
        }
    }

    private static string SelectMcpScheme(HttpContext context) =>
        TryGetAuthorizationHeader(context, out var header)
        && header.StartsWith(McpAuthenticationDefaults.PatBearerPrefix, StringComparison.OrdinalIgnoreCase)
            ? PersonalAccessTokenDefaults.AuthenticationScheme
            : McpAuthenticationDefaults.OAuthJwtScheme;

    private static string SelectApiOrMcpScheme(HttpContext context)
    {
        if (!TryGetAuthorizationHeader(context, out var header))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        if (header.StartsWith(McpAuthenticationDefaults.PatBearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return PersonalAccessTokenDefaults.AuthenticationScheme;
        }

        if (header.StartsWith(McpAuthenticationDefaults.BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var token = header[McpAuthenticationDefaults.BearerPrefix.Length..].Trim();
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

        return JwtBearerDefaults.AuthenticationScheme;
    }

    private static bool TryGetAuthorizationHeader(HttpContext context, out string header)
    {
        if (context.Request.Headers.TryGetValue(HeaderNames.Authorization, out var values))
        {
            header = values.ToString();
            return true;
        }

        header = string.Empty;
        return false;
    }

    private static void ConfigureJwtBearer(
        JwtBearerOptions options,
        TokenValidationParameters tokenValidationParameters,
        string wwwAuthenticateHeader
    )
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = tokenValidationParameters;
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.HttpContext.Response.Headers[HeaderNames.WWWAuthenticate] = wwwAuthenticateHeader;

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

    private static bool HasApiOrMcpScope(ClaimsPrincipal user, string requiredScope)
    {
        var isMcpIdentity =
            user.HasClaim(c => c.Type is AuthClaims.Scope or McpAuthenticationDefaults.ClientIdClaim)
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
