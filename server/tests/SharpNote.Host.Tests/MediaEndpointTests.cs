using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Host.Tests;

public class MediaEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Media_upload_etag_304_no_r2_reread_and_trash_revocation_work_end_to_end()
    {
        database.SkipIfUnavailable();
        var storage = new CountingMediaStorage();
        using var factory = database
            .NewHost(registrationEnabled: true)
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IMediaStorage>();
                    services.AddSingleton<IMediaStorage>(storage);
                })
            );
        using var client = factory.CreateClient();

        var userName = $"med_{Guid.CreateVersion7().ToString("N")[..12]}";
        using var reg = await client.PostAsync(
            "/api/auth/register",
            new StringContent(
                $$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"Media"}""",
                Encoding.UTF8,
                "application/json"
            )
        );
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        using var regDoc = JsonDocument.Parse(await reg.Content.ReadAsStringAsync());
        var token = regDoc.RootElement.GetProperty("accessToken").GetString()!;

        using var nbReq = new HttpRequestMessage(HttpMethod.Post, "/api/notebooks")
        {
            Content = new StringContent("""{"title":"Media","description":null,"slug":"media"}""", Encoding.UTF8, "application/json"),
        };
        nbReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var nbRes = await client.SendAsync(nbReq);
        Assert.Equal(HttpStatusCode.Created, nbRes.StatusCode);
        using var nbDoc = JsonDocument.Parse(await nbRes.Content.ReadAsStringAsync());
        var notebookId = nbDoc.RootElement.GetProperty("id").GetGuid();

        using var uploadReq = new HttpRequestMessage(HttpMethod.Post, "/api/media");
        uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4 };
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(fileContent, "file", "pic.png");
        form.Add(new StringContent("image"), "kind");
        form.Add(new StringContent(notebookId.ToString()), "notebookId");
        uploadReq.Content = form;

        using var uploadRes = await client.SendAsync(uploadReq);
        Assert.Equal(HttpStatusCode.Created, uploadRes.StatusCode);
        using var uploadDoc = JsonDocument.Parse(await uploadRes.Content.ReadAsStringAsync());
        var mediaId = uploadDoc.RootElement.GetProperty("id").GetGuid();
        var mediaUrl = uploadDoc.RootElement.GetProperty("url").GetString()!;
        Assert.Equal($"/api/media/{mediaId}", mediaUrl);

        using var getReq1 = new HttpRequestMessage(HttpMethod.Get, mediaUrl);
        getReq1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var getRes1 = await client.SendAsync(getReq1);
        Assert.Equal(HttpStatusCode.OK, getRes1.StatusCode);
        Assert.Equal(true, getRes1.Headers.CacheControl?.Private);
        Assert.Equal(true, getRes1.Headers.CacheControl?.NoCache);
        Assert.False(getRes1.Headers.CacheControl?.Public == true);
        var etag = getRes1.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(etag));
        Assert.Equal(1, storage.ReadCount);

        using var getReq2 = new HttpRequestMessage(HttpMethod.Get, mediaUrl);
        getReq2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        getReq2.Headers.TryAddWithoutValidation("If-None-Match", etag);
        using var getRes2 = await client.SendAsync(getReq2);
        Assert.Equal(HttpStatusCode.NotModified, getRes2.StatusCode);
        Assert.Equal(true, getRes2.Headers.CacheControl?.Private);
        Assert.Equal(true, getRes2.Headers.CacheControl?.NoCache);
        Assert.Equal(1, storage.ReadCount);

        using var anonGet = await client.GetAsync(mediaUrl);
        Assert.Equal(HttpStatusCode.NotFound, anonGet.StatusCode);

        using var trashReq = new HttpRequestMessage(HttpMethod.Post, $"/api/notebooks/{notebookId}/trash");
        trashReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var trashRes = await client.SendAsync(trashReq);
        Assert.Equal(HttpStatusCode.NoContent, trashRes.StatusCode);

        using var trashedGet = new HttpRequestMessage(HttpMethod.Get, mediaUrl);
        trashedGet.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        trashedGet.Headers.TryAddWithoutValidation("If-None-Match", etag);
        using var trashedRes = await client.SendAsync(trashedGet);
        Assert.Equal(HttpStatusCode.NotFound, trashedRes.StatusCode);

        using var legacySign = await client.PostAsync(
            "/api/media/sign",
            new StringContent("""{"ids":[]}""", Encoding.UTF8, "application/json")
        );
        Assert.True(legacySign.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);

        using var legacyStorage = await client.GetAsync("/api/storage/config");
        Assert.Equal(HttpStatusCode.NotFound, legacyStorage.StatusCode);

        using var legacyVault = await client.GetAsync("/api/vault");
        Assert.Equal(HttpStatusCode.NotFound, legacyVault.StatusCode);

        using var quotaReq = new HttpRequestMessage(HttpMethod.Get, "/api/media/quota");
        quotaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var quotaRes = await client.SendAsync(quotaReq);
        Assert.Equal(HttpStatusCode.OK, quotaRes.StatusCode);
        using var quotaDoc = JsonDocument.Parse(await quotaRes.Content.ReadAsStringAsync());
        Assert.Equal(bytes.Length, quotaDoc.RootElement.GetProperty("usedBytes").GetInt64());
        Assert.Equal(1_073_741_824L, quotaDoc.RootElement.GetProperty("maxTotalBytes").GetInt64());
        Assert.Equal(20_971_520L, quotaDoc.RootElement.GetProperty("maxFileSizeBytes").GetInt64());
    }

    [Fact]
    public async Task Upload_returns_503_when_storage_fails_without_persisting_metadata()
    {
        database.SkipIfUnavailable();
        var storage = new FailingMediaStorage();
        using var factory = database
            .NewHost(registrationEnabled: true)
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IMediaStorage>();
                    services.AddSingleton<IMediaStorage>(storage);
                })
            );
        using var client = factory.CreateClient();

        var userName = $"mfail_{Guid.CreateVersion7().ToString("N")[..10]}";
        using var reg = await client.PostAsync(
            "/api/auth/register",
            new StringContent(
                $$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"Fail"}""",
                Encoding.UTF8,
                "application/json"
            )
        );
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        using var regDoc = JsonDocument.Parse(await reg.Content.ReadAsStringAsync());
        var token = regDoc.RootElement.GetProperty("accessToken").GetString()!;

        using var uploadReq = new HttpRequestMessage(HttpMethod.Post, "/api/media");
        uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var form = new MultipartFormDataContent();
        var content = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4]);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(content, "file", "fail.png");
        uploadReq.Content = form;

        using var uploadRes = await client.SendAsync(uploadReq);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, uploadRes.StatusCode);

        using var quotaReq = new HttpRequestMessage(HttpMethod.Get, "/api/media/quota");
        quotaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var quotaRes = await client.SendAsync(quotaReq);
        using var quotaDoc = JsonDocument.Parse(await quotaRes.Content.ReadAsStringAsync());
        Assert.Equal(0L, quotaDoc.RootElement.GetProperty("usedBytes").GetInt64());
    }

    private sealed class FailingMediaStorage : IMediaStorage
    {
        public Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Simulated R2 outage");

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Simulated R2 outage");

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Simulated R2 outage");

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Simulated R2 outage");
    }

    private sealed class CountingMediaStorage : IMediaStorage
    {
        private readonly Dictionary<string, byte[]> _objects = [];

        public int ReadCount { get; private set; }

        public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
        {
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken);
            _objects[storageKey] = ms.ToArray();
        }

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
        {
            ReadCount++;
            return Task.FromResult<Stream?>(_objects.TryGetValue(storageKey, out var bytes) ? new MemoryStream(bytes) : null);
        }

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult(_objects.ContainsKey(storageKey));

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            _objects.Remove(storageKey);
            return Task.CompletedTask;
        }
    }
}
