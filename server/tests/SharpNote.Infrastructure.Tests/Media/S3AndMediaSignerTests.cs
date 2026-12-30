using System.Net;
using Microsoft.Extensions.Options;
using SharpNote.Application.Media;
using SharpNote.Domain.Media;
using SharpNote.Infrastructure.Media;

namespace SharpNote.Infrastructure.Tests.Media;

public sealed class S3AndMediaSignerTests
{
    private static IOptions<MediaUploadTicketOptions> CreateUploadTicketOptions() =>
        Options.Create(new MediaUploadTicketOptions { Key = "c2hhcnBub3RlLWRldi11cGxvYWQtdGlja2V0LWtleSE=" });

    private static MediaOptions CreateMediaOptions() =>
        new()
        {
            Endpoint = "https://account.r2.cloudflarestorage.com",
            Bucket = "my-bucket",
            Region = "auto",
            AccessKeyId = "AKIAEXAMPLE",
            SecretAccessKey = "secret-key",
            ForcePathStyle = true,
            MaxTotalStorageBytes = 1_073_741_824L,
            MaxFileSizeBytes = 20_971_520L,
        };

    [Fact]
    public async Task S3MediaStorage_signs_and_executes_put_get_head_delete_requests()
    {
        var captured = new List<(HttpMethod Method, Uri Uri, string? Auth, string? ContentType)>();
        var handler = new StubHttpMessageHandler(request =>
        {
            captured.Add(
                (
                    request.Method,
                    request.RequestUri!,
                    request.Headers.TryGetValues("Authorization", out var auth) ? auth.Single() : null,
                    request.Content?.Headers.ContentType?.MediaType
                )
            );

            return request.Method.Method switch
            {
                "PUT" => new HttpResponseMessage(HttpStatusCode.OK),
                "HEAD" => new HttpResponseMessage(
                    request.RequestUri!.AbsolutePath.EndsWith("missing") ? HttpStatusCode.NotFound : HttpStatusCode.OK
                ),
                "GET" => request.RequestUri!.AbsolutePath.EndsWith("missing")
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3, 4]) },
                "DELETE" => new HttpResponseMessage(HttpStatusCode.NoContent),
                _ => new HttpResponseMessage(HttpStatusCode.MethodNotAllowed),
            };
        });

        using var storage = new S3MediaStorage(handler, CreateMediaOptions(), TimeProvider.System);

        using (var ms = new MemoryStream([1, 2, 3, 4]))
        {
            await storage.SaveAsync("media/u/file.mp3", ms, "audio/mpeg", default);
        }

        Assert.True(await storage.ExistsAsync("media/u/file.mp3", default));
        Assert.False(await storage.ExistsAsync("media/u/missing", default));

        await using (var read = await storage.OpenReadAsync("media/u/file.mp3", default))
        {
            Assert.NotNull(read);
            using var copy = new MemoryStream();
            await read.CopyToAsync(copy);
            Assert.Equal([1, 2, 3, 4], copy.ToArray());
        }

        Assert.Null(await storage.OpenReadAsync("media/u/missing", default));
        await storage.DeleteAsync("media/u/file.mp3", default);

        Assert.All(captured, call =>
        {
            Assert.StartsWith("https://account.r2.cloudflarestorage.com/my-bucket/media/u/", call.Uri.ToString());
            Assert.NotNull(call.Auth);
            Assert.StartsWith("AWS4-HMAC-SHA256 ", call.Auth);
            Assert.Contains("SignedHeaders=host;x-amz-content-sha256;x-amz-date", call.Auth);
        });
        Assert.Equal("audio/mpeg", captured[0].ContentType);
    }

    [Fact]
    public async Task S3MediaStorage_retries_transient_503_without_disposing_caller_stream()
    {
        var attempts = 0;
        var uploadedPayloads = new List<byte[]>();
        var handler = new StubHttpMessageHandler(request =>
        {
            attempts++;
            using var copy = new MemoryStream();
            request.Content!.CopyToAsync(copy).GetAwaiter().GetResult();
            uploadedPayloads.Add(copy.ToArray());
            return attempts == 1 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : new HttpResponseMessage(HttpStatusCode.OK);
        });

        using var storage = new S3MediaStorage(handler, CreateMediaOptions(), TimeProvider.System);
        using var payload = new MemoryStream([10, 20, 30, 40]);

        await storage.SaveAsync("media/u/retry.png", payload, "image/png", default);

        Assert.Equal(2, attempts);
        Assert.True(payload.CanSeek);
        Assert.Equal([10, 20, 30, 40], uploadedPayloads[0]);
        Assert.Equal([10, 20, 30, 40], uploadedPayloads[1]);
    }

    [Fact]
    public void MediaOptionsValidator_requires_r2_settings_and_valid_limits()
    {
        var validator = new MediaOptionsValidator();

        Assert.True(validator.Validate(null, new MediaOptions()).Failed);
        Assert.True(validator.Validate(null, CreateMediaOptions()).Succeeded);

        var invalidEndpoint = CreateMediaOptions();
        invalidEndpoint.Endpoint = "https://account.r2.cloudflarestorage.com?foo=bar";
        Assert.True(validator.Validate(null, invalidEndpoint).Failed);

        var oversizedFile = CreateMediaOptions();
        oversizedFile.MaxFileSizeBytes = oversizedFile.MaxTotalStorageBytes + 1;
        Assert.True(validator.Validate(null, oversizedFile).Failed);
    }

    [Fact]
    public void HmacMediaUploadTicketService_is_stateless_reusable_requires_notebook_and_rejects_tampered_or_expired()
    {
        var service = new HmacMediaUploadTicketService(CreateUploadTicketOptions(), TimeProvider.System);
        var userId = Guid.CreateVersion7();
        var notebookId = Guid.CreateVersion7();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            service.CreateTicket(userId, MediaKind.Audio, Guid.Empty, TimeSpan.FromMinutes(15))
        );

        var issued = service.CreateTicket(userId, MediaKind.Audio, notebookId, TimeSpan.FromMinutes(15));
        Assert.True(service.TryValidate(issued.Ticket, out var payload));
        Assert.NotNull(payload);
        Assert.Equal(userId, payload.UserId);
        Assert.Equal(MediaKind.Audio, payload.Kind);
        Assert.Equal(notebookId, payload.NotebookId);

        Assert.True(service.TryValidate(issued.Ticket, out var secondPayload));
        Assert.Equal(payload.TicketId, secondPayload!.TicketId);

        Assert.False(service.TryValidate(issued.Ticket + "a", out _));
        Assert.False(service.TryValidate("invalid-ticket", out _));

        var expired = service.CreateTicket(userId, null, notebookId, TimeSpan.FromSeconds(-5));
        Assert.False(service.TryValidate(expired.Ticket, out _));
    }

    [Fact]
    public void MediaUploadTicketOptionsValidator_rejects_invalid_keys_and_accepts_32_byte_base64()
    {
        var validator = new MediaUploadTicketOptionsValidator();

        Assert.True(validator.Validate(null, new MediaUploadTicketOptions { Key = string.Empty }).Failed);
        Assert.True(validator.Validate(null, new MediaUploadTicketOptions { Key = "not-base64!" }).Failed);
        Assert.True(validator.Validate(null, new MediaUploadTicketOptions { Key = Convert.ToBase64String(new byte[16]) }).Failed);
        Assert.True(validator.Validate(null, CreateUploadTicketOptions().Value).Succeeded);
    }

    [Fact]
    public async Task S3MediaStorage_does_not_retry_non_transient_4xx_responses()
    {
        var attempts = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            attempts++;
            return new HttpResponseMessage(HttpStatusCode.Forbidden);
        });

        using var storage = new S3MediaStorage(handler, CreateMediaOptions(), TimeProvider.System);

        using var ms = new MemoryStream([1, 2, 3]);
        await Assert.ThrowsAsync<HttpRequestException>(() => storage.SaveAsync("media/u/denied.mp3", ms, "audio/mpeg", default));
        Assert.Equal(1, attempts);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
