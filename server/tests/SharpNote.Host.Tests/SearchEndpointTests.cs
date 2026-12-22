using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SharpNote.Host.Tests;

public class SearchEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Search_covers_page_titles_block_content_scopes_archived_and_permissions_end_to_end()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient();

        var ownerName = $"usr_{Guid.CreateVersion7().ToString("N")[..12]}";
        var token = await RegisterAsync(client, ownerName);

        var publicNbId = await CreateNotebookAsync(client, token, "Public Guide", "public-guide", "public");
        var privateNbId = await CreateNotebookAsync(client, token, "Private Journal", "private-journal", "private");

        var doc1Id = await CreatePageAsync(client, token, publicNbId, "Getting Started");
        var doc2Id = await CreatePageAsync(client, token, privateNbId, "Roadmap");
        var archivedId = await CreatePageAsync(client, token, privateNbId, "Old Archive");

        await ImportMarkdownAsync(client, token, doc1Id, "SharpNote supports lightning fast xylophone search.");
        await ImportMarkdownAsync(client, token, doc2Id, "Secret xylophone roadmap item.");
        await ImportMarkdownAsync(client, token, archivedId, "Archived xylophone note.");

        using var archiveRes = await SendAsync(
            client,
            HttpMethod.Put,
            $"/api/pages/{archivedId}",
            token,
            """{"title":"Old Archive","isArchived":true}"""
        );
        Assert.Equal(HttpStatusCode.OK, archiveRes.StatusCode);

        // Anonymous global search -> 401
        using var anonGlobal = await client.GetAsync("/api/search?q=xylophone");
        Assert.Equal(HttpStatusCode.Unauthorized, anonGlobal.StatusCode);

        // Anonymous public notebook search -> 200 with block hit
        using var anonPublic = await client.GetAsync($"/api/search?q=xylophone&notebookId={publicNbId}");
        Assert.Equal(HttpStatusCode.OK, anonPublic.StatusCode);
        using var anonPublicDoc = await ReadAsync(anonPublic);
        var publicItems = anonPublicDoc.RootElement.GetProperty("items");
        Assert.Equal(1, publicItems.GetArrayLength());
        Assert.Equal(doc1Id, publicItems[0].GetProperty("pageId").GetGuid());
        Assert.NotEqual(JsonValueKind.Null, publicItems[0].GetProperty("blockId").ValueKind);
        Assert.Contains("xylophone", publicItems[0].GetProperty("snippet").GetString()!);

        // Anonymous private notebook search -> 404
        using var anonPrivate = await client.GetAsync($"/api/search?q=xylophone&notebookId={privateNbId}");
        Assert.Equal(HttpStatusCode.NotFound, anonPrivate.StatusCode);

        // Authenticated global search -> excludes archived by default (2 hits: public + private)
        using var authGlobal = await SendAsync(client, HttpMethod.Get, "/api/search?q=xylophone", token);
        Assert.Equal(HttpStatusCode.OK, authGlobal.StatusCode);
        using var authGlobalDoc = await ReadAsync(authGlobal);
        Assert.Equal(2, authGlobalDoc.RootElement.GetProperty("items").GetArrayLength());

        // Authenticated global search with includeArchived=true -> 3 hits
        using var authGlobalArchived = await SendAsync(client, HttpMethod.Get, "/api/search?q=xylophone&includeArchived=true", token);
        Assert.Equal(HttpStatusCode.OK, authGlobalArchived.StatusCode);
        using var authGlobalArchivedDoc = await ReadAsync(authGlobalArchived);
        Assert.Equal(3, authGlobalArchivedDoc.RootElement.GetProperty("items").GetArrayLength());

        // Blank query -> 400
        using var blankRes = await SendAsync(client, HttpMethod.Get, "/api/search?q=%20%20", token);
        Assert.Equal(HttpStatusCode.BadRequest, blankRes.StatusCode);

        // One page with many matching blocks must not crowd out matches on another page
        var crowdingNbId = await CreateNotebookAsync(client, token, "Crowding", "crowding", "private");
        var olderPageId = await CreatePageAsync(client, token, crowdingNbId, "Older Doc");
        var busyPageId = await CreatePageAsync(client, token, crowdingNbId, "Busy Doc");

        await ImportMarkdownAsync(client, token, olderPageId, "quokka match one\n\nquokka match two");
        var manyParagraphs = string.Join("\n\n", Enumerable.Range(1, 10).Select(i => $"quokka busy block {i}"));
        await ImportMarkdownAsync(client, token, busyPageId, manyParagraphs);

        using var crowdingRes = await SendAsync(client, HttpMethod.Get, $"/api/search?q=quokka&notebookId={crowdingNbId}&limit=4", token);
        Assert.Equal(HttpStatusCode.OK, crowdingRes.StatusCode);
        using var crowdingDoc = await ReadAsync(crowdingRes);
        var crowdingItems = crowdingDoc.RootElement.GetProperty("items");
        Assert.Equal(4, crowdingItems.GetArrayLength());
        var distinctPageIds = crowdingItems.EnumerateArray().Select(item => item.GetProperty("pageId").GetGuid()).Distinct().ToList();
        Assert.Equal(2, distinctPageIds.Count);
    }

    private static async Task<string> RegisterAsync(HttpClient client, string userName)
    {
        using var reg = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        using var doc = await ReadAsync(reg);
        return doc.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task<Guid> CreateNotebookAsync(HttpClient client, string token, string title, string slug, string visibility)
    {
        using var res = await SendAsync(
            client,
            HttpMethod.Post,
            "/api/notebooks",
            token,
            $$"""{"title":"{{title}}","description":null,"slug":"{{slug}}"}"""
        );
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        using var doc = await ReadAsync(res);
        var notebookId = doc.RootElement.GetProperty("id").GetGuid();
        if (visibility == "public")
        {
            using var pub = await SendAsync(
                client,
                HttpMethod.Put,
                $"/api/notebooks/{notebookId}/visibility",
                token,
                """{"visibility":"public"}"""
            );
            Assert.Equal(HttpStatusCode.OK, pub.StatusCode);
        }
        return notebookId;
    }

    private static async Task<Guid> CreatePageAsync(HttpClient client, string token, Guid notebookId, string title)
    {
        using var res = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/pages",
            token,
            $$"""{"title":"{{title}}","kind":"document"}"""
        );
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        using var doc = await ReadAsync(res);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task ImportMarkdownAsync(HttpClient client, string token, Guid pageId, string markdown)
    {
        using var res = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/pages/{pageId}/markdown",
            token,
            JsonSerializer.Serialize(new { markdown, mode = "replace" })
        );
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, string token, string? body = null)
    {
        var request = new HttpRequestMessage(method, url);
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
