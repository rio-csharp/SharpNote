using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Auth;
using SharpNote.Host.Authentication;

namespace SharpNote.Host.Tests;

public sealed class OAuthEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Discovery_dcr_pkce_authorize_token_refresh_and_grant_revoke_work_end_to_end()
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

        using var authorizeRedirect = await client.GetAsync(
            $"/oauth/authorize?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code&code_challenge={codeChallenge}&code_challenge_method=S256&state=xyz"
        );
        Assert.Equal(HttpStatusCode.Redirect, authorizeRedirect.StatusCode);
        Assert.StartsWith("https://note.example.com/oauth/authorize?", authorizeRedirect.Headers.Location?.ToString());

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
        var familyId = grant.GetProperty("familyId").GetString()!;

        using var revokeGrantReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/oauth/grants/{familyId}");
        revokeGrantReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var revokeGrantRes = await client.SendAsync(revokeGrantReq);
        Assert.Equal(HttpStatusCode.NoContent, revokeGrantRes.StatusCode);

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

    private static string[] ReadScopes(JsonElement element) =>
        element.GetProperty("scopes").EnumerateArray().Select(scope => scope.GetString()!).ToArray();

    private static StringContent Json(string payload) => new(payload, Encoding.UTF8, "application/json");

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
