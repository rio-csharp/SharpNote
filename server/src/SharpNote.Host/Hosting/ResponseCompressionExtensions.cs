using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;

namespace SharpNote.Host.Hosting;

internal static class ResponseCompressionExtensions
{
    private static readonly string[] ExtraMimeTypes = ["application/problem+json", "image/svg+xml"];

    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteResponseCompression()
        {
            services.AddResponseCompression(options =>
            {
                options.EnableForHttps = true;
                options.Providers.Add<BrotliCompressionProvider>();
                options.Providers.Add<GzipCompressionProvider>();
                options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(ExtraMimeTypes);
            });

            services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
            services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);

            return services;
        }
    }
}
