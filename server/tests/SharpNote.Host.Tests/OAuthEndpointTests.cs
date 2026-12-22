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
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Auth;
using SharpNote.Application.OAuth.Abstractions;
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

    [Fact]
    public async Task Discovery_dcr_pkce_authorize_token_refresh_replacement_and_revoke_work_end_to_end()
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

        using var dcrSameName = await client.PostAsync(
            "/oauth/register",
            Json("""{"client_name":"Gemini MCP","redirect_uris":["https://vertexaisearch.cloud.google.com/oauth-redirect"]}""")
        );
        using var dcrSameNameDoc = await ReadAsync(dcrSameName);
        var secondClientId = dcrSameNameDoc.RootElement.GetProperty("client_id").GetString()!;
        Assert.NotEqual(clientId, secondClientId);

        const string redirectUri = "https://vertexaisearch.cloud.google.com/oauth-redirect";
        var codeVerifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var codeChallenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        using var ctxReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/oauth/authorize/context?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code&code_challenge={codeChallenge}&code_challenge_method=S256&scope=mcp%3Amanage&state=xyz&resource=https://note.example.com/mcp"
        );
        ctxReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var ctxRes = await client.SendAsync(ctxReq);
        Assert.Equal(HttpStatusCode.OK, ctxRes.StatusCode);
        using var ctxDoc = await ReadAsync(ctxRes);
        Assert.Equal("Gemini MCP", ctxDoc.RootElement.GetProperty("clientName").GetString());
        Assert.False(ctxDoc.RootElement.GetProperty("hasActiveGrant").GetBoolean());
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
        Assert.Equal(900, tokenDoc.RootElement.GetProperty("expires_in").GetInt32());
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
        Assert.Equal(900, rotatedDoc.RootElement.GetProperty("expires_in").GetInt32());
        var rotatedRefresh = rotatedDoc.RootElement.GetProperty("refresh_token").GetString()!;
        Assert.NotEqual(oauthRefreshToken, rotatedRefresh);

        // Second authorization for same client reports hasActiveGrant=true; approving without exchanging keeps old grant.
        using var ctx2Req = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/oauth/authorize/context?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code&code_challenge={codeChallenge}&code_challenge_method=S256&scope=mcp%3Amanage&resource=https://note.example.com/mcp"
        );
        ctx2Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var ctx2Res = await client.SendAsync(ctx2Req);
        using var ctx2Doc = await ReadAsync(ctx2Res);
        Assert.True(ctx2Doc.RootElement.GetProperty("hasActiveGrant").GetBoolean());

        using var ctxSameNameReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/oauth/authorize/context?client_id={Uri.EscapeDataString(secondClientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code&code_challenge={codeChallenge}&code_challenge_method=S256&scope=mcp%3Aread&resource=https://note.example.com/mcp"
        );
        ctxSameNameReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var ctxSameNameRes = await client.SendAsync(ctxSameNameReq);
        using var ctxSameNameDoc = await ReadAsync(ctxSameNameRes);
        Assert.False(ctxSameNameDoc.RootElement.GetProperty("hasActiveGrant").GetBoolean());

        using var approve2Req = new HttpRequestMessage(HttpMethod.Post, "/api/oauth/authorize/approve")
        {
            Content = Json(
                $$"""{"clientId":"{{clientId}}","redirectUri":"{{redirectUri}}","responseType":"code","scope":"mcp:manage","approvedScope":"mcp:read","codeChallenge":"{{codeChallenge}}","codeChallengeMethod":"S256","resource":"https://note.example.com/mcp","approve":true}"""
            ),
        };
        approve2Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var approve2Res = await client.SendAsync(approve2Req);
        using var approve2Doc = await ReadAsync(approve2Res);
        var authCode2 = System.Web.HttpUtility.ParseQueryString(
            new Uri(approve2Doc.RootElement.GetProperty("redirectUrl").GetString()!).Query
        )["code"]!;

        // Exchanging second code replaces old grant with read-only grant.
        using var token2Res = await client.PostAsync(
            "/oauth/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = authCode2,
                    ["redirect_uri"] = redirectUri,
                    ["client_id"] = clientId,
                    ["code_verifier"] = codeVerifier,
                    ["resource"] = "https://note.example.com/mcp",
                }
            )
        );
        Assert.Equal(HttpStatusCode.OK, token2Res.StatusCode);
        using var token2Doc = await ReadAsync(token2Res);
        Assert.Equal("mcp:read", token2Doc.RootElement.GetProperty("scope").GetString());
        var replacedRefresh = token2Doc.RootElement.GetProperty("refresh_token").GetString()!;

        using var oldRefreshAfterReplace = await client.PostAsync(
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
        Assert.Equal(HttpStatusCode.BadRequest, oldRefreshAfterReplace.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        using var grantsRes = await client.GetAsync("/api/oauth/grants");
        Assert.Equal(HttpStatusCode.OK, grantsRes.StatusCode);
        using var grantsDoc = await ReadAsync(grantsRes);
        var grant = Assert.Single(grantsDoc.RootElement.EnumerateArray());
        var sessionId = grant.GetProperty("sessionId").GetGuid();
        Assert.Equal(clientId, grant.GetProperty("clientId").GetString());
        Assert.Equal("https://note.example.com/mcp", grant.GetProperty("resource").GetString());
        Assert.Equal([AuthClaims.McpReadScope], ReadScopes(grant));
        Assert.False(grant.TryGetProperty("isRevoked", out _));
        Assert.False(grant.TryGetProperty("familyId", out _));

        using var revokeGrantRes = await client.DeleteAsync($"/api/oauth/grants/{sessionId}");
        Assert.Equal(HttpStatusCode.NoContent, revokeGrantRes.StatusCode);
        using var repeatRevokeRes = await client.DeleteAsync($"/api/oauth/grants/{sessionId}");
        Assert.Equal(HttpStatusCode.NotFound, repeatRevokeRes.StatusCode);

        using var grantsAfterRevoke = await client.GetAsync("/api/oauth/grants");
        using var grantsAfterDoc = await ReadAsync(grantsAfterRevoke);
        Assert.Empty(grantsAfterDoc.RootElement.EnumerateArray());

        using var historyDeleted = await client.DeleteAsync($"/api/oauth/grants/{sessionId}/history");
        Assert.Equal(HttpStatusCode.NotFound, historyDeleted.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        using var refreshAfterRevoke = await client.PostAsync(
            "/oauth/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = replacedRefresh,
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Distinct_codes_replace_one_grant_even_during_renewal(bool useMetadata)
    {
        database.SkipIfUnavailable();
        using var host = database.NewHost(registrationEnabled: true);
        using var factory = host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<ICimdDocumentFetcher>(new LoopbackClientMetadataFetcher("native"))
            )
        );
        using var client = factory.CreateClient();
        var userName = $"grant_{Guid.CreateVersion7().ToString("N")[..10]}";
        using var registerUser = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"Race User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, registerUser.StatusCode);
        using var userDoc = await ReadAsync(registerUser);
        var spaJwt = userDoc.RootElement.GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", spaJwt);
        var redirectUri = useMetadata ? "http://127.0.0.1:49152/callback" : "https://example.com/callback";
        var clientId = LoopbackClientMetadataFetcher.ClientId;
        if (!useMetadata)
        {
            using var dcr = await client.PostAsync(
                "/oauth/register",
                Json($$"""{"client_name":"Test","redirect_uris":["{{redirectUri}}"]}""")
            );
            using var registration = await ReadAsync(dcr);
            clientId = registration.RootElement.GetProperty("client_id").GetString()!;
        }

        var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        async Task<string> Approve()
        {
            using var response = await client.PostAsync(
                "/api/oauth/authorize/approve",
                Json(
                    $$"""{"clientId":"{{clientId}}","redirectUri":"{{redirectUri}}","responseType":"code","approvedScope":"mcp:read","codeChallenge":"{{challenge}}","codeChallengeMethod":"S256","approve":true}"""
                )
            );
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var doc = await ReadAsync(response);
            var url = new Uri(doc.RootElement.GetProperty("redirectUrl").GetString()!);
            return System.Web.HttpUtility.ParseQueryString(url.Query)["code"]!;
        }

        Task<HttpResponseMessage> Exchange(HttpClient sender, string code) =>
            sender.PostAsync(
                "/oauth/token",
                new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["grant_type"] = "authorization_code",
                        ["client_id"] = clientId,
                        ["redirect_uri"] = redirectUri,
                        ["code"] = code,
                        ["code_verifier"] = verifier,
                    }
                )
            );

        async Task<string?> Refresh(string token)
        {
            using var response = await client.PostAsync(
                "/oauth/token",
                new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["grant_type"] = "refresh_token",
                        ["client_id"] = clientId,
                        ["refresh_token"] = token,
                    }
                )
            );
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                using var error = await ReadAsync(response);
                Assert.Equal("invalid_grant", error.RootElement.GetProperty("error").GetString());
                return null;
            }
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var doc = await ReadAsync(response);
            return doc.RootElement.GetProperty("refresh_token").GetString()!;
        }

        async Task<string> ActiveSession()
        {
            using var response = await client.GetAsync("/api/oauth/grants");
            using var doc = await ReadAsync(response);
            return Assert.Single(doc.RootElement.EnumerateArray()).GetProperty("sessionId").GetString()!;
        }

        var first = await Approve();
        var second = await Approve();
        Assert.NotEqual(first, second);
        var exchanges = await Task.WhenAll(Exchange(client, first), Exchange(client, second));
        using var left = exchanges[0];
        using var right = exchanges[1];
        Assert.Equal(HttpStatusCode.OK, left.StatusCode);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        using var leftDoc = await ReadAsync(left);
        using var rightDoc = await ReadAsync(right);
        var active = await ActiveSession();
        var winner = Assert.Single(
            (
                await Task.WhenAll(
                    Refresh(leftDoc.RootElement.GetProperty("refresh_token").GetString()!),
                    Refresh(rightDoc.RootElement.GetProperty("refresh_token").GetString()!)
                )
            ).OfType<string>()
        );

        var replacement = await Approve();
        var generator = factory.Services.GetRequiredService<IOAuthTokenGenerator>();
        using var broken = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IOAuthTokenGenerator>(new FailingIssuer(generator)))
        );
        using var failingClient = broken.CreateClient();
        using var failed = await Exchange(failingClient, replacement);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(active, await ActiveSession());
        var afterFailure = await Refresh(winner);
        Assert.NotNull(afterFailure);

        var renewal = Refresh(afterFailure);
        using var replaced = await Exchange(client, replacement);
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        if (await renewal is { } successor)
        {
            Assert.Null(await Refresh(successor));
        }
        Assert.NotEqual(active, await ActiveSession());
        using var replacementDoc = await ReadAsync(replaced);
        Assert.NotNull(await Refresh(replacementDoc.RootElement.GetProperty("refresh_token").GetString()!));
    }

    private sealed class FailingIssuer(IOAuthTokenGenerator inner) : IOAuthTokenGenerator
    {
        public string GenerateClientId() => inner.GenerateClientId();

        public (string Plaintext, string Hash) GenerateOpaqueToken() => inner.GenerateOpaqueToken();

        public string? TryComputeOpaqueTokenHash(string token) => inner.TryComputeOpaqueTokenHash(token);

        public bool VerifyPkceS256(string codeVerifier, string expectedCodeChallenge) =>
            inner.VerifyPkceS256(codeVerifier, expectedCodeChallenge);

        public (string AccessToken, int ExpiresInSeconds) GenerateAccessToken(
            Guid userId,
            string clientId,
            string scope,
            string resource,
            DateTimeOffset nowUtc
        ) => throw new InvalidOperationException("Simulated signing failure.");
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
