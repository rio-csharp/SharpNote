using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SharpNote.Host.Tests;

public class NotebookCrudEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Create_list_get_update_rename_trash_restore_and_delete_work_end_to_end()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient();
        var userName = $"usr_{Guid.CreateVersion7().ToString("N")[..12]}";

        using var reg = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        using var regDoc = await ReadAsync(reg);
        var token = regDoc.RootElement.GetProperty("accessToken").GetString()!;

        using var create = await SendAsync(
            client,
            HttpMethod.Post,
            "/api/notebooks",
            token,
            """{"title":"First","description":"Note","slug":"first-note","visibility":"private"}"""
        );
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var createdDoc = await ReadAsync(create);
        var id = createdDoc.RootElement.GetProperty("id").GetGuid();

        using var get = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{id}", token);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);

        using var list = await SendAsync(client, HttpMethod.Get, "/api/notebooks?search=First&sort=title_asc", token);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listDoc = await ReadAsync(list);
        Assert.Equal(1, listDoc.RootElement.GetProperty("totalCount").GetInt32());

        using var update = await SendAsync(
            client,
            HttpMethod.Put,
            $"/api/notebooks/{id}",
            token,
            """{"title":"Renamed","description":null}"""
        );
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var rename = await SendAsync(client, HttpMethod.Put, $"/api/notebooks/{id}/slug", token, """{"slug":"renamed-note"}""");
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);

        using var trash = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{id}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, trash.StatusCode);

        using var trashList = await SendAsync(client, HttpMethod.Get, "/api/notebooks/trash", token);
        using var trashDoc = await ReadAsync(trashList);
        Assert.Equal(1, trashDoc.RootElement.GetProperty("totalCount").GetInt32());

        using var restore = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{id}/restore", token);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        using var trashAgain = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{id}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, trashAgain.StatusCode);

        using var delete = await SendAsync(client, HttpMethod.Delete, $"/api/notebooks/{id}", token);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using var missing = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{id}", token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, string token, string? json = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (json is not null)
        {
            request.Content = Json(json);
        }

        return client.SendAsync(request);
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
