using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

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
        using var factory = database.NewHost(registrationEnabled: true);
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
            var sortDescription = listNotebooks
                .JsonSchema.GetProperty("properties")
                .GetProperty("sort")
                .GetProperty("description")
                .GetString();
            Assert.Contains("'updated_desc', default", sortDescription);
            Assert.Contains("'created_desc'", sortDescription);
            Assert.Contains("'title_asc'", sortDescription);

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
            Assert.Contains("For move, null or omission puts it first", afterBlockDescription);

            var createPage = Assert.Single(tools, t => t.Name == "create_page");
            var kindDescription = createPage
                .JsonSchema.GetProperty("properties")
                .GetProperty("kind")
                .GetProperty("description")
                .GetString();
            Assert.Equal("Page kind: 'document' or 'folder'. Defaults to 'document'.", kindDescription);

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

            var blockedPublicCreate = await rwMcp.CallToolAsync(
                "create_notebook",
                new Dictionary<string, object?>
                {
                    ["title"] = "Blocked Public",
                    ["slug"] = "blocked-public",
                    ["visibility"] = " PUBLIC ",
                }
            );
            Assert.True(blockedPublicCreate.IsError);

            var blockedAccessCode = await rwMcp.CallToolAsync(
                "get_notebook_access_code",
                new Dictionary<string, object?> { ["notebookId"] = notebookId }
            );
            Assert.True(blockedAccessCode.IsError);

            var createdPage = await rwMcp.CallToolAsync(
                "create_page",
                new Dictionary<string, object?> { ["notebookId"] = notebookId, ["title"] = "Architecture" }
            );
            Assert.NotEqual(true, createdPage.IsError);
            using var pageDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(createdPage.Content[0]).Text);
            Assert.Equal("document", pageDoc.RootElement.GetProperty("kind").GetString());
            pageId = pageDoc.RootElement.GetProperty("id").GetGuid();

            var createdFolder = await rwMcp.CallToolAsync(
                "create_page",
                new Dictionary<string, object?>
                {
                    ["notebookId"] = notebookId,
                    ["title"] = "References",
                    ["kind"] = "folder",
                }
            );
            Assert.NotEqual(true, createdFolder.IsError);
            using var folderDoc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(createdFolder.Content[0]).Text);
            Assert.Equal("folder", folderDoc.RootElement.GetProperty("kind").GetString());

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
            var notebookId = nbDoc.RootElement.GetProperty("id").GetGuid();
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

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
