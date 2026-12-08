using Microsoft.AspNetCore.Mvc.Filters;

namespace SharpNote.Host.Hosting;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class NoStoreAttribute : ResultFilterAttribute
{
    public override void OnResultExecuting(ResultExecutingContext context)
    {
        var headers = context.HttpContext.Response.Headers;
        headers.CacheControl = "no-store, no-cache, must-revalidate";
        headers.Pragma = "no-cache";
    }
}
