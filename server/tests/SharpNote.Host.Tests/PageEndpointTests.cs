using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SharpNote.Host.Tests;

public class PageEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Page_lifecycle_tree_move_trash_restore_delete_and_validation_work_end_to_end()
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

        using var pubRes = await SendAsync(
            client,
            HttpMethod.Put,
            $"/api/notebooks/{notebookId}/visibility",
            token,
            """{"visibility":"public"}"""
        );
        Assert.Equal(HttpStatusCode.OK, pubRes.StatusCode);

        using var parentRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/pages",
            token,
            """{"title":"Getting Started","icon":"📘"}"""
        );
        Assert.Equal(HttpStatusCode.Created, parentRes.StatusCode);
        using var parentDoc = await ReadAsync(parentRes);
        var parentId = parentDoc.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("📘", parentDoc.RootElement.GetProperty("icon").GetString());
        Assert.Equal("getting-started", parentDoc.RootElement.GetProperty("slug").GetString());
        Assert.False(parentDoc.RootElement.TryGetProperty("kind", out _));
        Assert.False(parentDoc.RootElement.TryGetProperty("isArchived", out _));
        Assert.False(parentDoc.RootElement.TryGetProperty("sortKey", out _));

        using var duplicateTitleRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/pages",
            token,
            """{"title":"Getting Started"}"""
        );
        Assert.Equal(HttpStatusCode.Created, duplicateTitleRes.StatusCode);
        using var duplicateTitleDoc = await ReadAsync(duplicateTitleRes);
        Assert.Matches("^getting-started-[a-z0-9]{6}$", duplicateTitleDoc.RootElement.GetProperty("slug").GetString()!);
        var duplicateTitleId = duplicateTitleDoc.RootElement.GetProperty("id").GetGuid();

        using var cleanupDuplicateRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{duplicateTitleId}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, cleanupDuplicateRes.StatusCode);

        using var missingExpectedRes = await SendAsync(client, HttpMethod.Delete, $"/api/pages/{duplicateTitleId}", token);
        Assert.Equal(HttpStatusCode.BadRequest, missingExpectedRes.StatusCode);

        using var trashListInitRes = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/pages/trash", token);
        Assert.Equal(HttpStatusCode.OK, trashListInitRes.StatusCode);
        using var trashListInitDoc = await ReadAsync(trashListInitRes);
        var dupTrashedAt = trashListInitDoc.RootElement.GetProperty("items")[0].GetProperty("trashedAtUtc").GetString()!;

        using var staleDeleteRes = await SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/pages/{duplicateTitleId}?expectedTrashedAtUtc={Uri.EscapeDataString("2020-01-01T00:00:00Z")}",
            token
        );
        Assert.Equal(HttpStatusCode.Conflict, staleDeleteRes.StatusCode);

        using var deleteDuplicateRes = await SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/pages/{duplicateTitleId}?expectedTrashedAtUtc={Uri.EscapeDataString(dupTrashedAt)}",
            token
        );
        Assert.Equal(HttpStatusCode.NoContent, deleteDuplicateRes.StatusCode);

        using var childRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/pages",
            token,
            $$"""{"title":"Install","parentId":"{{parentId}}","slug":"install"}"""
        );
        Assert.Equal(HttpStatusCode.Created, childRes.StatusCode);
        using var childDoc = await ReadAsync(childRes);
        var childId = childDoc.RootElement.GetProperty("id").GetGuid();

        using var treeRes = await client.GetAsync($"/api/notebooks/{notebookId}/tree");
        Assert.Equal(HttpStatusCode.OK, treeRes.StatusCode);
        using var treeDoc = await ReadAsync(treeRes);
        Assert.Equal(1, treeDoc.RootElement.GetArrayLength());
        Assert.Equal("📘", treeDoc.RootElement[0].GetProperty("icon").GetString());
        Assert.Equal(1, treeDoc.RootElement[0].GetProperty("children").GetArrayLength());

        using var byUrlRes = await client.GetAsync($"/api/notebooks/by-url/{userName}/docs/pages/install");
        Assert.Equal(HttpStatusCode.OK, byUrlRes.StatusCode);

        // Old PUT /api/pages/{id} endpoint is removed.
        using var removedPutRes = await SendAsync(client, HttpMethod.Put, $"/api/pages/{childId}", token, """{"title":"Setup"}""");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, removedPutRes.StatusCode);

        using var titleRes = await SendAsync(client, HttpMethod.Put, $"/api/pages/{childId}/title", token, """{"title":"Setup"}""");
        Assert.Equal(HttpStatusCode.OK, titleRes.StatusCode);
        using var titleDoc = await ReadAsync(titleRes);
        Assert.Equal("Setup", titleDoc.RootElement.GetProperty("title").GetString());

        // Icon endpoint requires explicit icon property (400 on {}).
        using var missingIconRes = await SendAsync(client, HttpMethod.Put, $"/api/pages/{childId}/icon", token, "{}");
        Assert.Equal(HttpStatusCode.BadRequest, missingIconRes.StatusCode);

        using var setIconRes = await SendAsync(client, HttpMethod.Put, $"/api/pages/{childId}/icon", token, """{"icon":"⚙️"}""");
        Assert.Equal(HttpStatusCode.OK, setIconRes.StatusCode);
        using var setIconDoc = await ReadAsync(setIconRes);
        Assert.Equal("⚙️", setIconDoc.RootElement.GetProperty("icon").GetString());

        using var clearIconRes = await SendAsync(client, HttpMethod.Put, $"/api/pages/{childId}/icon", token, """{"icon":null}""");
        Assert.Equal(HttpStatusCode.OK, clearIconRes.StatusCode);
        using var clearIconDoc = await ReadAsync(clearIconRes);
        Assert.Equal(JsonValueKind.Null, clearIconDoc.RootElement.GetProperty("icon").ValueKind);

        using var slugRes = await SendAsync(client, HttpMethod.Put, $"/api/pages/{childId}/slug", token, """{"slug":"setup"}""");
        Assert.Equal(HttpStatusCode.OK, slugRes.StatusCode);

        // Move endpoint requires both parentId and afterPageId.
        using var missingMoveArgsRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{childId}/move",
            token,
            """{"parentId":null}"""
        );
        Assert.Equal(HttpStatusCode.BadRequest, missingMoveArgsRes.StatusCode);

        using var moveRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{childId}/move",
            token,
            """{"parentId":null,"afterPageId":null}"""
        );
        Assert.Equal(HttpStatusCode.OK, moveRes.StatusCode);

        using var moveBackRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{childId}/move",
            token,
            $$"""{"parentId":"{{parentId}}","afterPageId":null}"""
        );
        Assert.Equal(HttpStatusCode.OK, moveBackRes.StatusCode);

        using var trashRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{parentId}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, trashRes.StatusCode);

        using var trashListRes = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/pages/trash", token);
        Assert.Equal(HttpStatusCode.OK, trashListRes.StatusCode);
        using var trashListDoc = await ReadAsync(trashListRes);
        Assert.Equal(1, trashListDoc.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, trashListDoc.RootElement.GetProperty("items")[0].GetProperty("descendantCount").GetInt32());

        using var restoreRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{parentId}/restore", token);
        Assert.Equal(HttpStatusCode.OK, restoreRes.StatusCode);

        using var trashAgainRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{parentId}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, trashAgainRes.StatusCode);

        using var trashAgainListRes = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/pages/trash", token);
        Assert.Equal(HttpStatusCode.OK, trashAgainListRes.StatusCode);
        using var trashAgainListDoc = await ReadAsync(trashAgainListRes);
        var trashedAt = trashAgainListDoc.RootElement.GetProperty("items")[0].GetProperty("trashedAtUtc").GetString()!;

        using var deleteRes = await SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/pages/{parentId}?expectedTrashedAtUtc={Uri.EscapeDataString(trashedAt)}",
            token
        );
        Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);

        using var afterDelete = await SendAsync(client, HttpMethod.Get, $"/api/pages/{parentId}", token);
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
