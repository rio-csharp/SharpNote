using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;
using SharpNote.Application.Media;

namespace SharpNote.Host.Hosting;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class MediaUploadSizeLimitAttribute : Attribute, IFilterFactory
{
    private const long MultipartOverheadBytes = 1024L * 1024;

    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) =>
        new Filter(serviceProvider.GetRequiredService<MediaOptions>());

    private sealed class Filter(MediaOptions options) : IResourceFilter
    {
        public void OnResourceExecuting(ResourceExecutingContext context)
        {
            var limit =
                options.MaxFileSizeBytes > long.MaxValue - MultipartOverheadBytes
                    ? long.MaxValue
                    : options.MaxFileSizeBytes + MultipartOverheadBytes;

            var bodySizeFeature = context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodySizeFeature is { IsReadOnly: false })
            {
                bodySizeFeature.MaxRequestBodySize = limit;
            }

            context.HttpContext.Features.Set<IFormFeature>(
                new FormFeature(context.HttpContext.Request, new FormOptions { MultipartBodyLengthLimit = limit })
            );
        }

        public void OnResourceExecuted(ResourceExecutedContext context) { }
    }
}
