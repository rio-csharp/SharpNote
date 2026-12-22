using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SharpNote.Host.Tests;

public class PageEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Page_lifecycle_tree_move_trash_restore_delete_and_public_url_work_end_to_end()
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

        using var nbRes = await SendAsync(
            client,
            HttpMethod.Post,
            "/api/notebooks",
            token,
            """{"title":"Docs","description":null,"slug":"docs"}"""
        );
        Assert.Equal(HttpStatusCode.Created, nbRes.StatusCode);
        using var nbDoc = await ReadAsync(nbRes);
        var notebookId = nbDoc.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("private", nbDoc.RootElement.GetProperty("visibility").GetString());

        using var pubRes = await SendAsync(
            client,
            HttpMethod.Put,
            $"/api/notebooks/{notebookId}/visibility",
            token,
            """{"visibility":"public"}"""
        );
        Assert.Equal(HttpStatusCode.OK, pubRes.StatusCode);

        using var folderRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/pages",
            token,
            """{"title":"Getting Started","kind":"folder"}"""
        );
        Assert.Equal(HttpStatusCode.Created, folderRes.StatusCode);
        using var folderDoc = await ReadAsync(folderRes);
        var folderId = folderDoc.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("folder", folderDoc.RootElement.GetProperty("kind").GetString());
        Assert.Equal("getting-started", folderDoc.RootElement.GetProperty("slug").GetString());

        using var duplicateTitleRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/pages",
            token,
            """{"title":"Getting Started","kind":"document"}"""
        );
        Assert.Equal(HttpStatusCode.Created, duplicateTitleRes.StatusCode);
        using var duplicateTitleDoc = await ReadAsync(duplicateTitleRes);
        Assert.Equal("getting-started-2", duplicateTitleDoc.RootElement.GetProperty("slug").GetString());
        var duplicateTitleId = duplicateTitleDoc.RootElement.GetProperty("id").GetGuid();
        using var cleanupDuplicateRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{duplicateTitleId}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, cleanupDuplicateRes.StatusCode);
        using var deleteDuplicateRes = await SendAsync(client, HttpMethod.Delete, $"/api/pages/{duplicateTitleId}", token);
        Assert.Equal(HttpStatusCode.NoContent, deleteDuplicateRes.StatusCode);

        using var childRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/pages",
            token,
            $$"""{"title":"Install","parentId":"{{folderId}}","kind":"document","slug":"install"}"""
        );
        Assert.Equal(HttpStatusCode.Created, childRes.StatusCode);
        using var childDoc = await ReadAsync(childRes);
        var childId = childDoc.RootElement.GetProperty("id").GetGuid();

        using var treeRes = await client.GetAsync($"/api/notebooks/{notebookId}/tree");
        Assert.Equal(HttpStatusCode.OK, treeRes.StatusCode);
        using var treeDoc = await ReadAsync(treeRes);
        Assert.Equal(1, treeDoc.RootElement.GetArrayLength());
        Assert.Equal(1, treeDoc.RootElement[0].GetProperty("children").GetArrayLength());

        using var byUrlRes = await client.GetAsync($"/api/notebooks/by-url/{userName}/docs/pages/install");
        Assert.Equal(HttpStatusCode.OK, byUrlRes.StatusCode);

        using var updateRes = await SendAsync(
            client,
            HttpMethod.Put,
            $"/api/pages/{childId}",
            token,
            """{"title":"Setup","isArchived":true}"""
        );
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        using var updatedDoc = await ReadAsync(updateRes);
        Assert.True(updatedDoc.RootElement.GetProperty("isArchived").GetBoolean());

        using var slugRes = await SendAsync(client, HttpMethod.Put, $"/api/pages/{childId}/slug", token, """{"slug":"setup"}""");
        Assert.Equal(HttpStatusCode.OK, slugRes.StatusCode);

        using var moveRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{childId}/move", token, """{"parentId":null}""");
        Assert.Equal(HttpStatusCode.OK, moveRes.StatusCode);

        using var moveBackRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{childId}/move",
            token,
            $$"""{"parentId":"{{folderId}}"}"""
        );
        Assert.Equal(HttpStatusCode.OK, moveBackRes.StatusCode);

        using var trashRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{folderId}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, trashRes.StatusCode);

        using var trashListRes = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/pages/trash", token);
        Assert.Equal(HttpStatusCode.OK, trashListRes.StatusCode);
        using var trashListDoc = await ReadAsync(trashListRes);
        Assert.Equal(1, trashListDoc.RootElement.GetProperty("totalCount").GetInt32());

        using var restoreRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{folderId}/restore", token);
        Assert.Equal(HttpStatusCode.OK, restoreRes.StatusCode);

        using var trashAgainRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{folderId}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, trashAgainRes.StatusCode);

        using var deleteRes = await SendAsync(client, HttpMethod.Delete, $"/api/pages/{folderId}", token);
        Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);

        using var afterDelete = await SendAsync(client, HttpMethod.Get, $"/api/pages/{folderId}", token);
        Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string token, string? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = Json(body);
        }

        return client.SendAsync(request);
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
