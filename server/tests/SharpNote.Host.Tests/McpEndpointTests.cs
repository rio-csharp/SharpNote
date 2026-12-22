using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Host.Tests;

public sealed class McpEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Unauthenticated_mcp_request_returns_401_with_rfc9728_resource_metadata_header()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            "/mcp",
            new StringContent("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""", Encoding.UTF8, "application/json")
        );

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var wwwAuth = string.Join(", ", response.Headers.WwwAuthenticate.Select(h => h.ToString()));
        Assert.Contains("resource_metadata=\"https://note.example.com/.well-known/oauth-protected-resource\"", wwwAuth);
    }

    [Fact]
    public async Task Mcp_enforces_the_three_pat_tiers_and_the_approved_oauth_scope()
    {
        database.SkipIfUnavailable();
        var storage = new InMemoryMediaStorage();
        using var factory = database
            .NewHost(registrationEnabled: true)
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IMediaStorage>();
                    services.AddSingleton<IMediaStorage>(storage);
                })
            );
        using var apiClient = factory.CreateClient();

        var userName = $"mcp_{Guid.CreateVersion7().ToString("N")[..12]}";
        using var register = await apiClient.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"MCP User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        using var regDoc = await ReadAsync(register);
        var spaJwt = regDoc.RootElement.GetProperty("accessToken").GetString()!;

        var readPat = await CreatePatAsync(apiClient, spaJwt, "ReadOnly Agent", "read");
        var writePat = await CreatePatAsync(apiClient, spaJwt, "ReadWrite Agent", "write");
        var managePat = await CreatePatAsync(apiClient, spaJwt, "Manage Agent", "manage");

        await using (var readOnlyMcp = await ConnectMcpAsync(factory, readPat))
        {
            var tools = await readOnlyMcp.ListToolsAsync();
            Assert.True(tools.Count >= 35);
            Assert.Contains(tools, t => t.Name == "search_notes");
            Assert.Contains(tools, t => t.Name == "export_page_markdown");
            Assert.Contains(tools, t => t.Name == "import_page_markdown");

            var listNotebooks = Assert.Single(tools, t => t.Name == "list_notebooks");
            Assert.False(listNotebooks.JsonSchema.GetProperty("properties").TryGetProperty("sort", out _));
            Assert.DoesNotContain(tools, t => t.Name == "delete_notebook");
            Assert.DoesNotContain(tools, t => t.Name == "list_notebook_invitations");
            Assert.DoesNotContain(tools, t => t.Name == "accept_notebook_invitation");
            Assert.DoesNotContain(tools, t => t.Name == "decline_notebook_invitation");

            var changeSlug = Assert.Single(tools, t => t.Name == "change_notebook_slug");
            Assert.Contains("update_notebook", changeSlug.Description);
            Assert.DoesNotContain(tools, t => t.Name == "rename_notebook");

            var applyOps = Assert.Single(tools, t => t.Name == "apply_block_ops");
            var afterBlockDescription = applyOps
                .JsonSchema.GetProperty("properties")
                .GetProperty("ops")
                .GetProperty("items")
                .GetProperty("properties")
                .GetProperty("afterBlockId")
                .GetProperty("description")
                .GetString();
            Assert.Contains("Null or omission puts it first", afterBlockDescription);

            var createPage = Assert.Single(tools, t => t.Name == "create_page");
            var createPageProps = createPage.JsonSchema.GetProperty("properties");
            Assert.False(createPageProps.TryGetProperty("kind", out _));
            Assert.True(createPageProps.TryGetProperty("icon", out _));
            Assert.DoesNotContain(tools, t => t.Name == "update_page");
            Assert.DoesNotContain(tools, t => t.Name == "delete_page");
            Assert.Contains(tools, t => t.Name == "change_page_title");
            Assert.Contains(tools, t => t.Name == "change_page_icon");

            var prompts = await readOnlyMcp.ListPromptsAsync();
            Assert.Contains(prompts, p => p.Name == "summarize_page");

            var meResult = await readOnlyMcp.CallToolAsync("get_current_user");
            Assert.NotEqual(true, meResult.IsError);
            var meText = Assert.IsType<TextContentBlock>(meResult.Content[0]).Text;
            Assert.Contains(userName, meText);

            var forbiddenWrite = await readOnlyMcp.CallToolAsync(
                "create_notebook",
                new Dictionary<string, object?> { ["title"] = "Blocked", ["slug"] = "blocked" }
            );
            Assert.True(forbiddenWrite.IsError);
        }

        Guid pageId;
        await using (var rwMcp = await ConnectMcpAsync(factory, writePat))
        {
            var createdNb = await rwMcp.CallToolAsync(
                "create_notebook",
                new Dictionary<string, object?> { ["title"] = "MCP Notes", ["slug"] = "mcp-notes" }
            );
            Assert.NotEqual(true, createdNb.IsError);
            using var nbDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(createdNb.Content[0]).Text);
            var notebookId = nbDoc.RootElement.GetProperty("id").GetGuid();

            var forbiddenManagement = await rwMcp.CallToolAsync(
                "change_notebook_visibility",
                new Dictionary<string, object?> { ["notebookId"] = notebookId, ["visibility"] = "public" }
            );
            Assert.True(forbiddenManagement.IsError);

            var blockedAccessCode = await rwMcp.CallToolAsync(
                "get_notebook_access_code",
                new Dictionary<string, object?> { ["notebookId"] = notebookId }
            );
            Assert.True(blockedAccessCode.IsError);

            var createdPage = await rwMcp.CallToolAsync(
                "create_page",
                new Dictionary<string, object?>
                {
                    ["notebookId"] = notebookId,
                    ["title"] = "Architecture",
                    ["icon"] = "🏛️",
                }
            );
            Assert.NotEqual(true, createdPage.IsError);
            using var pageDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(createdPage.Content[0]).Text);
            Assert.False(pageDoc.RootElement.TryGetProperty("kind", out _));
            Assert.False(pageDoc.RootElement.TryGetProperty("isArchived", out _));
            Assert.False(pageDoc.RootElement.TryGetProperty("sortKey", out _));
            Assert.Equal("🏛️", pageDoc.RootElement.GetProperty("icon").GetString());
            pageId = pageDoc.RootElement.GetProperty("id").GetGuid();

            var createdChild = await rwMcp.CallToolAsync(
                "create_page",
                new Dictionary<string, object?>
                {
                    ["notebookId"] = notebookId,
                    ["title"] = "References",
                    ["parentId"] = pageId,
                }
            );
            Assert.NotEqual(true, createdChild.IsError);
            using var childDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(createdChild.Content[0]).Text);
            Assert.Equal(pageId, childDoc.RootElement.GetProperty("parentId").GetGuid());

            var replaced = await rwMcp.CallToolAsync(
                "import_page_markdown",
                new Dictionary<string, object?>
                {
                    ["pageId"] = pageId,
                    ["markdown"] = "# Overview\n\nSharpNote supports MCP.",
                    ["mode"] = "replace",
                }
            );
            Assert.NotEqual(true, replaced.IsError);

            var appended = await rwMcp.CallToolAsync(
                "import_page_markdown",
                new Dictionary<string, object?>
                {
                    ["pageId"] = pageId,
                    ["markdown"] = "Appended paragraph via MCP.\n\n> 引用第一行\n> 引用第二行",
                    ["mode"] = "append",
                }
            );
            Assert.NotEqual(true, appended.IsError);

            var exported = await rwMcp.CallToolAsync("export_page_markdown", new Dictionary<string, object?> { ["pageId"] = pageId });
            Assert.NotEqual(true, exported.IsError);
            var markdown = Assert.IsType<TextContentBlock>(exported.Content[0]).Text;
            Assert.Contains("SharpNote supports MCP.", markdown);
            Assert.Contains("Appended paragraph via MCP.", markdown);
            Assert.Contains("> 引用第一行  \n> 引用第二行", markdown);

            var searchResult = await rwMcp.CallToolAsync("search_notes", new Dictionary<string, object?> { ["query"] = "Appended" });
            Assert.NotEqual(true, searchResult.IsError);
            Assert.Contains("Architecture", Assert.IsType<TextContentBlock>(searchResult.Content[0]).Text);

            var resource = await rwMcp.ReadResourceAsync($"sharpnote://pages/{pageId}/markdown");
            var resourceText = Assert.IsType<TextResourceContents>(resource.Contents[0]).Text;
            Assert.Contains("SharpNote supports MCP.", resourceText);

            var prompt = await rwMcp.GetPromptAsync("summarize_page", new Dictionary<string, object?> { ["pageId"] = pageId });
            Assert.NotEmpty(prompt.Messages);
        }

        await using (var manageMcp = await ConnectMcpAsync(factory, managePat))
        {
            var createdNb = await manageMcp.CallToolAsync(
                "create_notebook",
                new Dictionary<string, object?>
                {
                    ["title"] = "Managed",
                    ["slug"] = "managed",
                    ["visibility"] = "public",
                }
            );
            Assert.NotEqual(true, createdNb.IsError);
            using var nbDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(createdNb.Content[0]).Text);
            Assert.Equal("private", nbDoc.RootElement.GetProperty("visibility").GetString());
            var notebookId = nbDoc.RootElement.GetProperty("id").GetGuid();

            var deleteException = await Assert.ThrowsAsync<ModelContextProtocol.McpProtocolException>(() =>
                manageMcp.CallToolAsync("delete_notebook", new Dictionary<string, object?> { ["notebookId"] = notebookId }).AsTask()
            );
            Assert.Contains("delete_notebook", deleteException.Message);

            var deletePageException = await Assert.ThrowsAsync<ModelContextProtocol.McpProtocolException>(() =>
                manageMcp.CallToolAsync("delete_page", new Dictionary<string, object?> { ["pageId"] = pageId }).AsTask()
            );
            Assert.Contains("delete_page", deletePageException.Message);
            var changedSlug = await manageMcp.CallToolAsync(
                "change_notebook_slug",
                new Dictionary<string, object?> { ["notebookId"] = notebookId, ["slug"] = "new-managed-slug" }
            );
            Assert.NotEqual(true, changedSlug.IsError);
            using var changedDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(changedSlug.Content[0]).Text);
            Assert.Equal("new-managed-slug", changedDoc.RootElement.GetProperty("slug").GetString());
            Assert.Equal("Managed", changedDoc.RootElement.GetProperty("title").GetString());

            var code = await manageMcp.CallToolAsync(
                "get_notebook_access_code",
                new Dictionary<string, object?> { ["notebookId"] = notebookId }
            );
            Assert.NotEqual(true, code.IsError);
        }

        var oauthToken = await IssueOAuthTokenAsync(apiClient, spaJwt);
        await using (var oauthMcp = await ConnectMcpAsync(factory, oauthToken))
        {
            var meResult = await oauthMcp.CallToolAsync("get_current_user");
            Assert.NotEqual(true, meResult.IsError);
            Assert.Contains(userName, Assert.IsType<TextContentBlock>(meResult.Content[0]).Text);

            var exported = await oauthMcp.CallToolAsync("export_page_markdown", new Dictionary<string, object?> { ["pageId"] = pageId });
            Assert.NotEqual(true, exported.IsError);
            Assert.Contains("SharpNote supports MCP.", Assert.IsType<TextContentBlock>(exported.Content[0]).Text);

            var forbiddenWrite = await oauthMcp.CallToolAsync(
                "create_notebook",
                new Dictionary<string, object?> { ["title"] = "Blocked OAuth", ["slug"] = "blocked-oauth" }
            );
            Assert.True(forbiddenWrite.IsError);
        }
    }

    [Fact]
    public async Task Mcp_media_tools_and_ticket_and_pat_uploads_work_end_to_end()
    {
        database.SkipIfUnavailable();
        var storage = new InMemoryMediaStorage();
        using var factory = database
            .NewHost(registrationEnabled: true)
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IMediaStorage>();
                    services.AddSingleton<IMediaStorage>(storage);
                })
            );
        using var apiClient = factory.CreateClient();

        var userName = $"mcpmedia_{Guid.CreateVersion7().ToString("N")[..10]}";
        using var register = await apiClient.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"MCP Media"}""")
        );
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        using var regDoc = await ReadAsync(register);
        var spaJwt = regDoc.RootElement.GetProperty("accessToken").GetString()!;

        var readPat = await CreatePatAsync(apiClient, spaJwt, "Media Read", "read");
        var writePat = await CreatePatAsync(apiClient, spaJwt, "Media Write", "write");

        await using (var readMcp = await ConnectMcpAsync(factory, readPat))
        {
            var quotaResult = await readMcp.CallToolAsync("get_media_quota");
            Assert.NotEqual(true, quotaResult.IsError);
            using var quotaDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(quotaResult.Content[0]).Text);
            Assert.True(quotaDoc.RootElement.GetProperty("maxFileSizeBytes").GetInt64() > 0);

            var blockedTicket = await readMcp.CallToolAsync("create_media_upload_ticket");
            Assert.True(blockedTicket.IsError);
        }

        await using (var writeMcp = await ConnectMcpAsync(factory, writePat))
        {
            var createdNb = await writeMcp.CallToolAsync(
                "create_notebook",
                new Dictionary<string, object?> { ["title"] = "Media Book", ["slug"] = "media-book" }
            );
            Assert.NotEqual(true, createdNb.IsError);
            using var nbDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(createdNb.Content[0]).Text);
            var notebookId = nbDoc.RootElement.GetProperty("id").GetGuid();

            var ticketResult = await writeMcp.CallToolAsync(
                "create_media_upload_ticket",
                new Dictionary<string, object?> { ["kind"] = "audio", ["notebookId"] = notebookId }
            );
            Assert.NotEqual(true, ticketResult.IsError);
            using var ticketDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(ticketResult.Content[0]).Text);
            var relativeUploadUrl = ticketDoc.RootElement.GetProperty("relativeUploadUrl").GetString()!;
            var ticketHeader = ticketDoc.RootElement.GetProperty("ticketHeader").GetString()!;
            var ticket = ticketDoc.RootElement.GetProperty("ticket").GetString()!;
            Assert.Equal("/api/media/ticket-upload", relativeUploadUrl);
            Assert.Equal("X-Upload-Ticket", ticketHeader);
            Assert.False(string.IsNullOrWhiteSpace(ticket));
            Assert.Equal("audio", ticketDoc.RootElement.GetProperty("kind").GetString());

            using (var wrongKindForm = new MultipartFormDataContent())
            {
                wrongKindForm.Add(new ByteArrayContent([0x89, 0x50, 0x4E, 0x47]), "file", "cover.png");
                using var wrongKindReq = new HttpRequestMessage(HttpMethod.Post, relativeUploadUrl) { Content = wrongKindForm };
                wrongKindReq.Headers.TryAddWithoutValidation(ticketHeader, ticket);
                using var wrongKindRes = await apiClient.SendAsync(wrongKindReq);
                Assert.Equal(HttpStatusCode.BadRequest, wrongKindRes.StatusCode);
            }

            var audioBytes = Encoding.UTF8.GetBytes("ID3-test-audio-payload");
            Guid uploadedMediaId;
            using (var audioForm = new MultipartFormDataContent())
            {
                audioForm.Add(new ByteArrayContent(audioBytes), "file", "clip.mp3");
                using var uploadReq = new HttpRequestMessage(HttpMethod.Post, relativeUploadUrl) { Content = audioForm };
                uploadReq.Headers.TryAddWithoutValidation(ticketHeader, ticket);
                using var uploadRes = await apiClient.SendAsync(uploadReq);
                Assert.Equal(HttpStatusCode.Created, uploadRes.StatusCode);
                using var uploadDoc = await ReadAsync(uploadRes);
                uploadedMediaId = uploadDoc.RootElement.GetProperty("id").GetGuid();
                Assert.Equal("audio", uploadDoc.RootElement.GetProperty("kind").GetString());
                Assert.Equal($"/api/media/{uploadedMediaId}", uploadDoc.RootElement.GetProperty("url").GetString());
            }

            using (var markdownForm = new MultipartFormDataContent())
            {
                markdownForm.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("# Not allowed")), "file", "note.md");
                using var markdownReq = new HttpRequestMessage(HttpMethod.Post, relativeUploadUrl) { Content = markdownForm };
                markdownReq.Headers.TryAddWithoutValidation(ticketHeader, ticket);
                using var markdownRes = await apiClient.SendAsync(markdownReq);
                Assert.Equal(HttpStatusCode.BadRequest, markdownRes.StatusCode);
            }

            using (var replayForm = new MultipartFormDataContent())
            {
                replayForm.Add(new ByteArrayContent(audioBytes), "file", "clip2.mp3");
                using var replayReq = new HttpRequestMessage(HttpMethod.Post, relativeUploadUrl) { Content = replayForm };
                replayReq.Headers.TryAddWithoutValidation(ticketHeader, ticket);
                using var replayRes = await apiClient.SendAsync(replayReq);
                Assert.Equal(HttpStatusCode.Created, replayRes.StatusCode);
                using var replayDoc = await ReadAsync(replayRes);
                var secondMediaId = replayDoc.RootElement.GetProperty("id").GetGuid();
                Assert.NotEqual(uploadedMediaId, secondMediaId);
            }

            var mediaUrl = $"/api/media/{uploadedMediaId}";

            using (var downloadReq = new HttpRequestMessage(HttpMethod.Get, mediaUrl))
            {
                downloadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
                using var downloadRes = await apiClient.SendAsync(downloadReq);
                Assert.Equal(HttpStatusCode.OK, downloadRes.StatusCode);
                var downloaded = await downloadRes.Content.ReadAsByteArrayAsync();
                Assert.Equal(audioBytes, downloaded);
            }

            var deleteResult = await writeMcp.CallToolAsync(
                "delete_media",
                new Dictionary<string, object?> { ["mediaId"] = uploadedMediaId }
            );
            Assert.NotEqual(true, deleteResult.IsError);

            using (var afterDeleteReq = new HttpRequestMessage(HttpMethod.Get, mediaUrl))
            {
                afterDeleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
                using var afterDeleteRes = await apiClient.SendAsync(afterDeleteReq);
                Assert.Equal(HttpStatusCode.NotFound, afterDeleteRes.StatusCode);
            }
        }

        using (var readQuotaReq = new HttpRequestMessage(HttpMethod.Get, "/api/media/quota"))
        {
            readQuotaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", readPat);
            using var readQuotaRes = await apiClient.SendAsync(readQuotaReq);
            Assert.Equal(HttpStatusCode.OK, readQuotaRes.StatusCode);
        }

        using (var blockedUploadForm = new MultipartFormDataContent())
        {
            blockedUploadForm.Add(new ByteArrayContent([1, 2, 3, 4]), "file", "blocked.png");
            using var blockedReq = new HttpRequestMessage(HttpMethod.Post, "/api/media") { Content = blockedUploadForm };
            blockedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", readPat);
            using var blockedRes = await apiClient.SendAsync(blockedReq);
            Assert.Equal(HttpStatusCode.Forbidden, blockedRes.StatusCode);
        }

        Guid directMediaId;
        using (var directForm = new MultipartFormDataContent())
        {
            directForm.Add(new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A]), "file", "diagram.png");
            using var directReq = new HttpRequestMessage(HttpMethod.Post, "/api/media") { Content = directForm };
            directReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", writePat);
            using var directRes = await apiClient.SendAsync(directReq);
            Assert.Equal(HttpStatusCode.Created, directRes.StatusCode);
            using var directDoc = await ReadAsync(directRes);
            directMediaId = directDoc.RootElement.GetProperty("id").GetGuid();
        }

        using (var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/media/{directMediaId}"))
        {
            deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", writePat);
            using var deleteRes = await apiClient.SendAsync(deleteReq);
            Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);
        }
    }

    private static async Task<McpClient> ConnectMcpAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        string bearerToken
    )
    {
        var httpClient = factory.CreateClient();
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(httpClient.BaseAddress!, "/mcp") },
            httpClient,
            ownsHttpClient: true
        );
        return await McpClient.CreateAsync(transport);
    }

    private static async Task<string> CreatePatAsync(HttpClient client, string spaJwt, string name, string scope)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/tokens")
        {
            Content = Json($$"""{"name":"{{name}}","scope":"{{scope}}"}"""),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        using var doc = await ReadAsync(res);
        return doc.RootElement.GetProperty("plaintextToken").GetString()!;
    }

    private static async Task<string> IssueOAuthTokenAsync(HttpClient client, string spaJwt)
    {
        const string redirectUri = "https://vertexaisearch.cloud.google.com/oauth-redirect";
        using var dcr = await client.PostAsync(
            "/oauth/register",
            Json($$"""{"client_name":"Gemini Test","redirect_uris":["{{redirectUri}}"]}""")
        );
        Assert.Equal(HttpStatusCode.Created, dcr.StatusCode);
        using var dcrDoc = await ReadAsync(dcr);
        var clientId = dcrDoc.RootElement.GetProperty("client_id").GetString()!;

        var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        using var approveReq = new HttpRequestMessage(HttpMethod.Post, "/api/oauth/authorize/approve")
        {
            Content = Json(
                $$"""{"clientId":"{{clientId}}","redirectUri":"{{redirectUri}}","responseType":"code","scope":"mcp:manage","approvedScope":"mcp:read","state":"s1","codeChallenge":"{{challenge}}","codeChallengeMethod":"S256","resource":"https://note.example.com/mcp","approve":true}"""
            ),
        };
        approveReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var approveRes = await client.SendAsync(approveReq);
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        using var approveDoc = await ReadAsync(approveRes);
        var callbackUri = new Uri(approveDoc.RootElement.GetProperty("redirectUrl").GetString()!);
        var code = System.Web.HttpUtility.ParseQueryString(callbackUri.Query)["code"]!;

        using var tokenRes = await client.PostAsync(
            "/oauth/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = code,
                    ["redirect_uri"] = redirectUri,
                    ["client_id"] = clientId,
                    ["code_verifier"] = verifier,
                    ["resource"] = "https://note.example.com/mcp",
                }
            )
        );
        Assert.Equal(HttpStatusCode.OK, tokenRes.StatusCode);
        using var tokenDoc = await ReadAsync(tokenRes);
        return tokenDoc.RootElement.GetProperty("access_token").GetString()!;
    }

    private static StringContent Json(string payload) => new(payload, Encoding.UTF8, "application/json");

    private sealed class InMemoryMediaStorage : IMediaStorage
    {
        private readonly Dictionary<string, byte[]> _objects = [];

        public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
        {
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken);
            _objects[storageKey] = ms.ToArray();
        }

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(_objects.TryGetValue(storageKey, out var bytes) ? new MemoryStream(bytes) : null);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult(_objects.ContainsKey(storageKey));

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            _objects.Remove(storageKey);
            return Task.CompletedTask;
        }
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
