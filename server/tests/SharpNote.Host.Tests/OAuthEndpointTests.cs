using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Auth;
using SharpNote.Host.Authentication;
using SharpNote.Infrastructure.OAuth;

namespace SharpNote.Host.Tests;

public sealed class OAuthEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Public_authorization_endpoint_redirects_to_the_same_origin_consent_page()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var metadata = await client.GetAsync("/.well-known/oauth-authorization-server");
        using var document = await ReadAsync(metadata);
        Assert.Equal("https://note.example.com/oauth/authorize", document.RootElement.GetProperty("authorization_endpoint").GetString());

        const string query = "?client_id=test&redirect_uri=https%3A%2F%2Fexample.com%2Fcallback&state=a%2Bb";
        using var response = await client.GetAsync($"/oauth/authorize{query}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"https://note.example.com/connect/authorize{query}", response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Discovery_dcr_pkce_authorize_token_refresh_and_grant_deletion_work_end_to_end(bool revokeFirst)
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var prm = await client.GetAsync("/.well-known/oauth-protected-resource");
        Assert.Equal(HttpStatusCode.OK, prm.StatusCode);
        using var prmDoc = await ReadAsync(prm);
        Assert.Equal("https://note.example.com/mcp", prmDoc.RootElement.GetProperty("resource").GetString());

        using var asMeta = await client.GetAsync("/.well-known/oauth-authorization-server");
        Assert.Equal(HttpStatusCode.OK, asMeta.StatusCode);
        using var asDoc = await ReadAsync(asMeta);
        Assert.Equal("https://note.example.com", asDoc.RootElement.GetProperty("issuer").GetString());
        Assert.True(asDoc.RootElement.GetProperty("client_id_metadata_document_supported").GetBoolean());

        var userName = $"oauth_{Guid.CreateVersion7().ToString("N")[..10]}";
        using var registerUser = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"OAuth User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, registerUser.StatusCode);
        using var userDoc = await ReadAsync(registerUser);
        var spaJwt = userDoc.RootElement.GetProperty("accessToken").GetString()!;
        var userId = userDoc.RootElement.GetProperty("user").GetProperty("id").GetString()!;

        using var dcr = await client.PostAsync(
            "/oauth/register",
            Json("""{"client_name":"Gemini MCP","redirect_uris":["https://vertexaisearch.cloud.google.com/oauth-redirect"]}""")
        );
        Assert.Equal(HttpStatusCode.Created, dcr.StatusCode);
        using var dcrDoc = await ReadAsync(dcr);
        var clientId = dcrDoc.RootElement.GetProperty("client_id").GetString()!;
        const string redirectUri = "https://vertexaisearch.cloud.google.com/oauth-redirect";

        var codeVerifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var codeChallenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        var authorizeQuery =
            $"?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code&code_challenge={codeChallenge}&code_challenge_method=S256&state=xyz";
        using var authorizeRedirect = await client.GetAsync($"/oauth/authorize{authorizeQuery}");
        Assert.Equal(HttpStatusCode.Redirect, authorizeRedirect.StatusCode);
        Assert.Equal($"https://note.example.com/connect/authorize{authorizeQuery}", authorizeRedirect.Headers.Location?.OriginalString);

        using var ctxReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/oauth/authorize/context?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code&code_challenge={codeChallenge}&code_challenge_method=S256&scope=mcp%3Amanage&state=xyz&resource=https://note.example.com/mcp"
        );
        ctxReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var ctxRes = await client.SendAsync(ctxReq);
        Assert.Equal(HttpStatusCode.OK, ctxRes.StatusCode);
        using var ctxDoc = await ReadAsync(ctxRes);
        Assert.Equal("Gemini MCP", ctxDoc.RootElement.GetProperty("clientName").GetString());
        Assert.Equal([AuthClaims.McpReadScope, AuthClaims.McpWriteScope, AuthClaims.McpManageScope], ReadScopes(ctxDoc.RootElement));

        using var approveReq = new HttpRequestMessage(HttpMethod.Post, "/api/oauth/authorize/approve")
        {
            Content = Json(
                $$"""{"clientId":"{{clientId}}","redirectUri":"{{redirectUri}}","responseType":"code","scope":"mcp:manage","approvedScope":"mcp:write","state":"xyz","codeChallenge":"{{codeChallenge}}","codeChallengeMethod":"S256","resource":"https://note.example.com/mcp","approve":true}"""
            ),
        };
        approveReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var approveRes = await client.SendAsync(approveReq);
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        using var approveDoc = await ReadAsync(approveRes);
        var callbackUri = new Uri(approveDoc.RootElement.GetProperty("redirectUrl").GetString()!);
        var query = System.Web.HttpUtility.ParseQueryString(callbackUri.Query);
        var authCode = query["code"]!;
        Assert.Equal("xyz", query["state"]);
        Assert.Equal("https://note.example.com", query["iss"]);

        using var badPkce = await client.PostAsync(
            "/oauth/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = authCode,
                    ["redirect_uri"] = redirectUri,
                    ["client_id"] = clientId,
                    ["code_verifier"] = new string('a', 43),
                }
            )
        );
        Assert.Equal(HttpStatusCode.BadRequest, badPkce.StatusCode);

        using var tokenRes = await client.PostAsync(
            "/oauth/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = authCode,
                    ["redirect_uri"] = redirectUri,
                    ["client_id"] = clientId,
                    ["code_verifier"] = codeVerifier,
                    ["resource"] = "https://note.example.com/mcp",
                }
            )
        );
        Assert.Equal(HttpStatusCode.OK, tokenRes.StatusCode);
        using var tokenDoc = await ReadAsync(tokenRes);
        Assert.Equal("mcp:read mcp:write", tokenDoc.RootElement.GetProperty("scope").GetString());
        var oauthAccessToken = tokenDoc.RootElement.GetProperty("access_token").GetString()!;
        var oauthRefreshToken = tokenDoc.RootElement.GetProperty("refresh_token").GetString()!;

        using (var scope = factory.Services.CreateScope())
        {
            var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            httpContext.Request.Headers.Authorization = $"Bearer {oauthAccessToken}";
            var authResult = await httpContext.AuthenticateAsync(McpAuthenticationDefaults.McpBearerScheme);
            Assert.True(authResult.Succeeded);
            Assert.Equal(userId, authResult.Principal!.FindFirst(AuthClaims.Subject)?.Value);
            var scopes = authResult.Principal.FindAll(AuthClaims.Scope).Select(c => c.Value).ToArray();
            Assert.Equal([AuthClaims.McpReadScope, AuthClaims.McpWriteScope], scopes);
        }

        using var oauthOnSpaTokens = new HttpRequestMessage(HttpMethod.Get, "/api/tokens");
        oauthOnSpaTokens.Headers.Authorization = new AuthenticationHeaderValue("Bearer", oauthAccessToken);
        using var spaRejected = await client.SendAsync(oauthOnSpaTokens);
        Assert.Equal(HttpStatusCode.Unauthorized, spaRejected.StatusCode);

        using var refreshRes = await client.PostAsync(
            "/oauth/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = oauthRefreshToken,
                    ["client_id"] = clientId,
                }
            )
        );
        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
        using var rotatedDoc = await ReadAsync(refreshRes);
        Assert.Equal("mcp:read mcp:write", rotatedDoc.RootElement.GetProperty("scope").GetString());
        var rotatedRefresh = rotatedDoc.RootElement.GetProperty("refresh_token").GetString()!;
        Assert.NotEqual(oauthRefreshToken, rotatedRefresh);

        using var grantsReq = new HttpRequestMessage(HttpMethod.Get, "/api/oauth/grants");
        grantsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var grantsRes = await client.SendAsync(grantsReq);
        Assert.Equal(HttpStatusCode.OK, grantsRes.StatusCode);
        using var grantsDoc = await ReadAsync(grantsRes);
        var grant = Assert.Single(grantsDoc.RootElement.EnumerateArray());
        Assert.Equal([AuthClaims.McpReadScope, AuthClaims.McpWriteScope], ReadScopes(grant));
        Assert.False(grant.GetProperty("isRevoked").GetBoolean());
        var familyId = grant.GetProperty("familyId").GetGuid();
        var historyUrl = $"/api/oauth/grants/{familyId}/history";
        using var other = factory.CreateClient();
        var otherName = $"other_{Guid.NewGuid():N}"[..16];
        using var registration = await other.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{otherName}}@example.com","userName":"{{otherName}}","password":"Passw0rd!","displayName":"Other"}""")
        );
        using var otherDoc = await ReadAsync(registration);
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            otherDoc.RootElement.GetProperty("accessToken").GetString()
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        if (revokeFirst)
        {
            using var revokeGrantRes = await client.DeleteAsync($"/api/oauth/grants/{familyId}");
            Assert.Equal(HttpStatusCode.NoContent, revokeGrantRes.StatusCode);
            using var revokedList = await client.GetAsync("/api/oauth/grants");
            using var revokedDoc = await ReadAsync(revokedList);
            var revoked = Assert.Single(revokedDoc.RootElement.EnumerateArray());
            Assert.True(revoked.GetProperty("isRevoked").GetBoolean());
            Assert.Equal(familyId, revoked.GetProperty("familyId").GetGuid());
        }

        using var otherList = await other.GetAsync("/api/oauth/grants");
        using var otherGrants = await ReadAsync(otherList);
        Assert.Empty(otherGrants.RootElement.EnumerateArray());
        using var denied = await other.DeleteAsync(historyUrl);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        await using var db = database.CreateContext();
        var rows = db.OAuthRefreshTokens.Where(t => t.FamilyId == familyId);
        Assert.Equal(2, await rows.CountAsync(TestContext.Current.CancellationToken));
        if (!revokeFirst)
        {
            await DeleteHistoryAsync();
        }
        client.DefaultRequestHeaders.Authorization = null;

        using var refreshAfterRevoke = await client.PostAsync(
            "/oauth/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = rotatedRefresh,
                    ["client_id"] = clientId,
                }
            )
        );
        Assert.Equal(HttpStatusCode.BadRequest, refreshAfterRevoke.StatusCode);
        if (revokeFirst)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
            await DeleteHistoryAsync();
        }

        async Task DeleteHistoryAsync()
        {
            using var deleted = await client.DeleteAsync(historyUrl);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.False(await rows.AnyAsync(TestContext.Current.CancellationToken));
            using var repeated = await client.DeleteAsync(historyUrl);
            Assert.Equal(HttpStatusCode.NotFound, repeated.StatusCode);
            using var remaining = await client.GetAsync("/api/oauth/grants");
            using var remainingDoc = await ReadAsync(remaining);
            Assert.Empty(remainingDoc.RootElement.EnumerateArray());
        }
    }

    [Fact]
    public async Task Concurrent_code_exchange_and_refresh_rotation_only_allow_one_winner()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient();

        var userName = $"race_{Guid.CreateVersion7().ToString("N")[..10]}";
        using var registerUser = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"Race User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, registerUser.StatusCode);
        using var userDoc = await ReadAsync(registerUser);
        var spaJwt = userDoc.RootElement.GetProperty("accessToken").GetString()!;

        const string redirectUri = "https://vertexaisearch.cloud.google.com/oauth-redirect";
        using var dcr = await client.PostAsync(
            "/oauth/register",
            Json($$"""{"client_name":"Race Client","redirect_uris":["{{redirectUri}}"]}""")
        );
        using var dcrDoc = await ReadAsync(dcr);
        var clientId = dcrDoc.RootElement.GetProperty("client_id").GetString()!;

        var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        using var approveReq = new HttpRequestMessage(HttpMethod.Post, "/api/oauth/authorize/approve")
        {
            Content = Json(
                $$"""{"clientId":"{{clientId}}","redirectUri":"{{redirectUri}}","responseType":"code","approvedScope":"mcp:read","state":"s","codeChallenge":"{{challenge}}","codeChallengeMethod":"S256","resource":"https://note.example.com","approve":true}"""
            ),
        };
        approveReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var approveRes = await client.SendAsync(approveReq);
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        using var approveDoc = await ReadAsync(approveRes);
        var authCode = System.Web.HttpUtility.ParseQueryString(
            new Uri(approveDoc.RootElement.GetProperty("redirectUrl").GetString()!).Query
        )["code"]!;

        var codeTasks = Enumerable
            .Range(0, 5)
            .Select(_ =>
                client.PostAsync(
                    "/oauth/token",
                    new FormUrlEncodedContent(
                        new Dictionary<string, string>
                        {
                            ["grant_type"] = "authorization_code",
                            ["code"] = authCode,
                            ["redirect_uri"] = redirectUri,
                            ["client_id"] = clientId,
                            ["code_verifier"] = verifier,
                            ["resource"] = "https://note.example.com",
                        }
                    )
                )
            )
            .ToArray();

        var codeResponses = await Task.WhenAll(codeTasks);
        var winningCodeResponse = Assert.Single(codeResponses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(4, codeResponses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        using var winningDoc = await ReadAsync(winningCodeResponse);
        var refreshToken = winningDoc.RootElement.GetProperty("refresh_token").GetString()!;
        foreach (var r in codeResponses)
        {
            r.Dispose();
        }

        using var badResourceRefresh = await client.PostAsync(
            "/oauth/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = refreshToken,
                    ["client_id"] = clientId,
                    ["resource"] = "https://other.example.com/mcp",
                }
            )
        );
        Assert.Equal(HttpStatusCode.BadRequest, badResourceRefresh.StatusCode);

        var refreshTasks = Enumerable
            .Range(0, 5)
            .Select(_ =>
                client.PostAsync(
                    "/oauth/token",
                    new FormUrlEncodedContent(
                        new Dictionary<string, string>
                        {
                            ["grant_type"] = "refresh_token",
                            ["refresh_token"] = refreshToken,
                            ["client_id"] = clientId,
                            ["resource"] = "https://note.example.com",
                        }
                    )
                )
            )
            .ToArray();

        var refreshResponses = await Task.WhenAll(refreshTasks);
        Assert.Equal(1, refreshResponses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(4, refreshResponses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        foreach (var r in refreshResponses)
        {
            r.Dispose();
        }
    }

    [Theory]
    [InlineData("native", "127.0.0.1", true)]
    [InlineData(null, "localhost", true)]
    [InlineData("web", "localhost", false)]
    public async Task Client_metadata_allows_only_the_loopback_port_to_vary_for_native_and_public_clients(
        string? applicationType,
        string callbackHost,
        bool allowsLoopbackPort
    )
    {
        database.SkipIfUnavailable();
        using var host = database.NewHost(registrationEnabled: true);
        using var factory = host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<ICimdDocumentFetcher>(new LoopbackClientMetadataFetcher(applicationType))
            )
        );
        using var client = factory.CreateClient();

        var userName = $"native_{Guid.CreateVersion7().ToString("N")[..10]}";
        using var register = await client.PostAsync(
            "/api/auth/register",
            Json(
                $$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"Native Client User"}"""
            )
        );
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        using var userDoc = await ReadAsync(register);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            userDoc.RootElement.GetProperty("accessToken").GetString()
        );

        const string clientId = LoopbackClientMetadataFetcher.ClientId;
        var acceptedRedirect = $"http://{callbackHost}:49152/callback";
        var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        Task<HttpResponseMessage> Prepare(string redirect) =>
            client.GetAsync(
                $"/api/oauth/authorize/context?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirect)}&response_type=code&code_challenge={challenge}&code_challenge_method=S256&scope=mcp%3Aread"
            );

        using var prepared = await Prepare(acceptedRedirect);
        if (!allowsLoopbackPort)
        {
            Assert.Equal(HttpStatusCode.BadRequest, prepared.StatusCode);
            using var exactMatch = await Prepare($"http://{callbackHost}/callback");
            Assert.Equal(HttpStatusCode.OK, exactMatch.StatusCode);
            return;
        }

        Assert.Equal(HttpStatusCode.OK, prepared.StatusCode);
        using var preparedDoc = await ReadAsync(prepared);
        Assert.Equal([AuthClaims.McpReadScope], ReadScopes(preparedDoc.RootElement));

        foreach (
            var unregistered in new[]
            {
                $"http://{callbackHost}:49152/other",
                $"http://{callbackHost}:49152/other/../callback",
                $"http://{callbackHost}:49152/callback?other=1",
                "http://127.0.0.2:49152/callback",
            }
        )
        {
            using var invalid = await Prepare(unregistered);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        Task<HttpResponseMessage> Approve(string? selected) =>
            client.PostAsync(
                "/api/oauth/authorize/approve",
                Json(
                    $$"""{"clientId":"{{clientId}}","redirectUri":"{{acceptedRedirect}}","responseType":"code","scope":"mcp:read","approvedScope":{{JsonSerializer.Serialize(selected)}},"codeChallenge":"{{challenge}}","codeChallengeMethod":"S256","approve":true}"""
                )
            );

        foreach (var invalidScope in new[] { null, AuthClaims.McpWriteScope, AuthClaims.McpManageScope, "mcp:read mcp:write" })
        {
            using var rejected = await Approve(invalidScope);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        using var approved = await Approve(AuthClaims.McpReadScope);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        using var approvedDoc = await ReadAsync(approved);
        var callback = new Uri(approvedDoc.RootElement.GetProperty("redirectUrl").GetString()!);
        Assert.Equal(acceptedRedirect, callback.GetLeftPart(UriPartial.Path));
        var code = System.Web.HttpUtility.ParseQueryString(callback.Query)["code"]!;

        Task<HttpResponseMessage> Exchange(string redirect) =>
            client.PostAsync(
                "/oauth/token",
                new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["grant_type"] = "authorization_code",
                        ["code"] = code,
                        ["redirect_uri"] = redirect,
                        ["client_id"] = clientId,
                        ["code_verifier"] = verifier,
                    }
                )
            );

        using var wrongPort = await Exchange($"http://{callbackHost}:49153/callback");
        Assert.Equal(HttpStatusCode.BadRequest, wrongPort.StatusCode);
        using var token = await Exchange(acceptedRedirect);
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        using var tokenDoc = await ReadAsync(token);
        Assert.Equal(AuthClaims.McpReadScope, tokenDoc.RootElement.GetProperty("scope").GetString());
    }

    private sealed class LoopbackClientMetadataFetcher(string? applicationType) : ICimdDocumentFetcher
    {
        public const string ClientId = "https://1.1.1.1/oauth/client.json";

        public Task<string?> FetchJsonAsync(Uri uri, CancellationToken cancellationToken)
        {
            var applicationTypeProperty = applicationType is null
                ? ""
                : $"\"application_type\":{JsonSerializer.Serialize(applicationType)},";
            return Task.FromResult<string?>(
                $$"""{"client_id":"{{ClientId}}","client_name":"Loopback client",{{applicationTypeProperty}}"redirect_uris":["http://127.0.0.1/callback","http://localhost/callback"],"token_endpoint_auth_method":"none"}"""
            );
        }
    }

    private static string[] ReadScopes(JsonElement element) =>
        element.GetProperty("scopes").EnumerateArray().Select(scope => scope.GetString()!).ToArray();

    private static StringContent Json(string payload) => new(payload, Encoding.UTF8, "application/json");

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
