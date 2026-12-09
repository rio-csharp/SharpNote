using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace SharpNote.Host.Hosting;

internal sealed class DefaultAuthenticationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext httpContext)
    {
        var endpoint = httpContext.GetEndpoint();
        if (
            endpoint is RouteEndpoint
            && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
            && endpoint.Metadata.GetMetadata<IAuthorizeData>() is null
            && httpContext.User.Identity?.IsAuthenticated != true
        )
        {
            await httpContext.ChallengeAsync();
            return;
        }

        await next(httpContext);
    }
}
