using System.Text.Json;

namespace SharpNote.Host.Controllers;

internal sealed class SseStreamWriter(HttpResponse response)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public void Start()
    {
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        response.Headers.Append("X-Accel-Buffering", "no");
    }

    public async Task WriteEventAsync(string type, object? data, CancellationToken cancellationToken)
    {
        await response.WriteAsync($"event: {type}\ndata: {JsonSerializer.Serialize(data, JsonOptions)}\n\n", cancellationToken);
        await response.Body.FlushAsync(cancellationToken);
    }
}
