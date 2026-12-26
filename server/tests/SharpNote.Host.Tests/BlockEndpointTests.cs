using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SharpNote.Host.Tests;

public class BlockEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Blocks_batch_markdown_import_export_and_public_read_work_end_to_end()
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
            """{"title":"Notes","description":null,"slug":"notes"}"""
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

        using var docRes = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/pages", token, """{"title":"Spec"}""");
        Assert.Equal(HttpStatusCode.Created, docRes.StatusCode);
        using var docJson = await ReadAsync(docRes);
        var pageId = docJson.RootElement.GetProperty("id").GetGuid();

        using var childRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/pages",
            token,
            $$"""{"title":"Child","parentId":"{{pageId}}"}"""
        );
        Assert.Equal(HttpStatusCode.Created, childRes.StatusCode);
        using var childJson = await ReadAsync(childRes);
        var childId = childJson.RootElement.GetProperty("id").GetGuid();

        using var parentBlocksRes = await client.GetAsync($"/api/pages/{pageId}/blocks");
        Assert.Equal(HttpStatusCode.OK, parentBlocksRes.StatusCode);

        using var batchRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{pageId}/blocks/batch",
            token,
            """
            {
              "ops": [
                {
                  "op": "insert",
                  "tempId": "h1",
                  "type": "heading",
                  "content": { "level": 1, "spans": [{ "text": "Overview", "marks": [] }] }
                },
                {
                  "op": "insert",
                  "tempId": "p1",
                  "type": "paragraph",
                  "afterBlockId": "h1",
                  "content": { "spans": [{ "text": "Hello SharpNote", "marks": [{ "kind": "bold" }] }] }
                }
              ]
            }
            """
        );
        Assert.Equal(HttpStatusCode.OK, batchRes.StatusCode);
        using var batchDoc = await ReadAsync(batchRes);
        Assert.Equal(2, batchDoc.RootElement.GetProperty("results").GetArrayLength());
        Assert.False(batchDoc.RootElement.TryGetProperty("rekeyed", out _));
        Assert.False(batchDoc.RootElement.GetProperty("results")[0].TryGetProperty("sortKey", out _));

        using var publicBlocksRes = await client.GetAsync($"/api/pages/{pageId}/blocks");
        Assert.Equal(HttpStatusCode.OK, publicBlocksRes.StatusCode);
        using var publicBlocksDoc = await ReadAsync(publicBlocksRes);
        Assert.Equal(2, publicBlocksDoc.RootElement.GetArrayLength());
        var firstBlock = publicBlocksDoc.RootElement[0];
        Assert.False(firstBlock.TryGetProperty("sortKey", out _));
        Assert.False(firstBlock.TryGetProperty("createdAtUtc", out _));
        Assert.False(firstBlock.TryGetProperty("updatedAtUtc", out _));

        using var publicMarkdownRes = await client.GetAsync($"/api/pages/{pageId}/markdown");
        Assert.Equal(HttpStatusCode.OK, publicMarkdownRes.StatusCode);
        Assert.Contains("spec.md", publicMarkdownRes.Content.Headers.ContentDisposition?.ToString() ?? string.Empty);
        var exportedMarkdown = await publicMarkdownRes.Content.ReadAsStringAsync();
        Assert.Contains("# Overview", exportedMarkdown);
        Assert.Contains("**Hello SharpNote**", exportedMarkdown);

        using var importRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{pageId}/markdown",
            token,
            """{"markdown":"## Imported\n\n- [x] Ship blocks","mode":"replace"}"""
        );
        Assert.Equal(HttpStatusCode.OK, importRes.StatusCode);
        using var importDoc = await ReadAsync(importRes);
        Assert.Equal(2, importDoc.RootElement.GetArrayLength());

        using var nestedImportRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{pageId}/markdown",
            token,
            """{"markdown":"- Parent\n  - Child\n    - Grandchild","mode":"replace"}"""
        );
        Assert.Equal(HttpStatusCode.OK, nestedImportRes.StatusCode);
        using var nestedImportDoc = await ReadAsync(nestedImportRes);
        Assert.Equal(3, nestedImportDoc.RootElement.GetArrayLength());
        var rootListId = nestedImportDoc
            .RootElement.EnumerateArray()
            .First(block => block.GetProperty("parentBlockId").ValueKind == JsonValueKind.Null)
            .GetProperty("id")
            .GetGuid();
        var descendantExpectations = nestedImportDoc
            .RootElement.EnumerateArray()
            .Where(block => block.GetProperty("id").GetGuid() != rootListId)
            .Select(block => new { blockId = block.GetProperty("id").GetGuid(), baseVersion = block.GetProperty("version").GetInt64() })
            .ToArray();

        using var deleteParentRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{pageId}/blocks/batch",
            token,
            JsonSerializer.Serialize(
                new
                {
                    ops = new[]
                    {
                        new
                        {
                            op = "delete",
                            blockId = rootListId.ToString(),
                            baseVersion = 1,
                            expectedDescendants = descendantExpectations,
                        },
                    },
                }
            )
        );
        Assert.Equal(HttpStatusCode.OK, deleteParentRes.StatusCode);

        using var afterDeleteRes = await client.GetAsync($"/api/pages/{pageId}/blocks");
        Assert.Equal(HttpStatusCode.OK, afterDeleteRes.StatusCode);
        using var afterDeleteDoc = await ReadAsync(afterDeleteRes);
        Assert.Equal(0, afterDeleteDoc.RootElement.GetArrayLength());

        using var nestedAgainRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{pageId}/markdown",
            token,
            """{"markdown":"- Parent\n  - Child\n    - Grandchild","mode":"replace"}"""
        );
        Assert.Equal(HttpStatusCode.OK, nestedAgainRes.StatusCode);

        var nativeUrl = $"/api/pages/{pageId}/native";
        var snapshot = await client.GetStringAsync(nativeUrl);
        using var malformed = await SendAsync(
            client,
            HttpMethod.Post,
            nativeUrl,
            token,
            JsonSerializer.Serialize(new { document = "{}", mode = "replace" })
        );
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal(snapshot, await client.GetStringAsync(nativeUrl));
        using var append = await SendAsync(
            client,
            HttpMethod.Post,
            nativeUrl,
            token,
            JsonSerializer.Serialize(new { document = snapshot, mode = "append" })
        );
        Assert.Equal(HttpStatusCode.OK, append.StatusCode);
        using var appended = await ReadAsync(append);
        Assert.Equal(6, appended.RootElement.GetArrayLength());
        using var replace = await SendAsync(
            client,
            HttpMethod.Post,
            nativeUrl,
            token,
            JsonSerializer.Serialize(new { document = snapshot, mode = "replace" })
        );
        Assert.Equal(HttpStatusCode.OK, replace.StatusCode);
        Assert.Equal(snapshot, await client.GetStringAsync(nativeUrl));

        var largeDocument = JsonSerializer.Serialize(
            new
            {
                schemaVersion = 1,
                blocks = Enumerable.Repeat(
                    new
                    {
                        type = "code",
                        content = new { code = new string('x', 60000), language = "math" },
                        children = Array.Empty<object>(),
                    },
                    20
                ),
            }
        );
        using var largeImport = await SendAsync(
            client,
            HttpMethod.Post,
            nativeUrl,
            token,
            JsonSerializer.Serialize(new { document = largeDocument, mode = "replace" })
        );
        Assert.Equal(HttpStatusCode.OK, largeImport.StatusCode);
        var largeSnapshot = await client.GetStringAsync(nativeUrl);
        Assert.True(largeSnapshot.Length > 1_100_000);
        using var restore = await SendAsync(
            client,
            HttpMethod.Post,
            nativeUrl,
            token,
            JsonSerializer.Serialize(new { document = largeSnapshot, mode = "replace" })
        );
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.Equal(largeSnapshot, await client.GetStringAsync(nativeUrl));

        using var replaceNestedRes = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{pageId}/markdown",
            token,
            """{"markdown":"- New Parent\n  - New Child","mode":"replace"}"""
        );
        Assert.Equal(HttpStatusCode.OK, replaceNestedRes.StatusCode);

        using var trashPageRes = await SendAsync(client, HttpMethod.Post, $"/api/pages/{pageId}/trash", token);
        Assert.Equal(HttpStatusCode.NoContent, trashPageRes.StatusCode);
        using var trashListRes = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/pages/trash", token);
        Assert.Equal(HttpStatusCode.OK, trashListRes.StatusCode);
        using var trashListDoc = await ReadAsync(trashListRes);
        var trashedAt = trashListDoc.RootElement.GetProperty("items")[0].GetProperty("trashedAtUtc").GetString()!;
        Assert.Equal(1, trashListDoc.RootElement.GetProperty("items")[0].GetProperty("descendantCount").GetInt32());
        using var deletePageRes = await SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/pages/{pageId}?expectedTrashedAtUtc={Uri.EscapeDataString(trashedAt)}",
            token
        );
        Assert.Equal(HttpStatusCode.NoContent, deletePageRes.StatusCode);
        _ = childId;
    }

    private static StringContent Json(string payload) => new(payload, Encoding.UTF8, "application/json");

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        string token,
        string? body = null
    )
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = Json(body);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
