using System.Net.Http.Headers;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharpNote.Host.Tests;

public class ResponseCompressionTests
{
    [Theory]
    [InlineData("gzip")]
    [InlineData("br")]
    public async Task Json_responses_are_compressed_when_accepted(string encoding)
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue(encoding));

        using var response = await client.SendAsync(request);

        Assert.True(response.IsSuccessStatusCode);
        Assert.Contains(encoding, response.Content.Headers.ContentEncoding);
    }

    [Fact]
    public void Sse_mime_type_is_excluded_from_compression()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        var options = factory.Services.GetRequiredService<IOptions<ResponseCompressionOptions>>().Value;

        Assert.True(options.EnableForHttps);
        Assert.DoesNotContain("text/event-stream", options.MimeTypes, StringComparer.OrdinalIgnoreCase);
    }
}
