using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Auth;
using SharpNote.Host.Authentication;

namespace SharpNote.Host.Tests;

public sealed class PersonalAccessTokenEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Create_list_authenticate_and_revoke_pat_work_end_to_end()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient();
        var userName = $"pat_{Guid.CreateVersion7().ToString("N")[..12]}";
        var email = $"{userName}@example.com";

        using var register = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{email}}","userName":"{{userName}}","password":"Passw0rd!","displayName":"PAT User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        using var registerDoc = await ReadAsync(register);
        var jwt = registerDoc.RootElement.GetProperty("accessToken").GetString()!;
        var userId = registerDoc.RootElement.GetProperty("user").GetProperty("id").GetString()!;

        using var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/tokens")
        {
            Content = Json("""{"name":"Claude Code","scope":"manage"}"""),
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        using var createResponse = await client.SendAsync(createRequest);
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        using var createDoc = await ReadAsync(createResponse);
        var plaintext = createDoc.RootElement.GetProperty("plaintextToken").GetString()!;
        var tokenElement = createDoc.RootElement.GetProperty("token");
        var tokenId = tokenElement.GetProperty("id").GetString()!;
        Assert.StartsWith("sn_pat_", plaintext, StringComparison.Ordinal);
        Assert.Equal("Claude Code", tokenElement.GetProperty("name").GetString());
        Assert.Equal("manage", tokenElement.GetProperty("scope").GetString());
        Assert.False(tokenElement.TryGetProperty("revokedAtUtc", out _));

        using var defaultScopeRequest = new HttpRequestMessage(HttpMethod.Post, "/api/tokens")
        {
            Content = Json("""{"name":"Default scope"}"""),
        };
        defaultScopeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        using var defaultScopeResponse = await client.SendAsync(defaultScopeRequest);
        Assert.Equal(HttpStatusCode.OK, defaultScopeResponse.StatusCode);
        using var defaultScopeDoc = await ReadAsync(defaultScopeResponse);
        Assert.Equal("read", defaultScopeDoc.RootElement.GetProperty("token").GetProperty("scope").GetString());

        using var listRequest = new HttpRequestMessage(HttpMethod.Get, "/api/tokens");
        listRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        using var listResponse = await client.SendAsync(listRequest);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        using var listDoc = await ReadAsync(listResponse);
        Assert.Equal(2, listDoc.RootElement.GetArrayLength());

        using var patOnTokenMgmt = new HttpRequestMessage(HttpMethod.Get, "/api/tokens");
        patOnTokenMgmt.Headers.Authorization = new AuthenticationHeaderValue("Bearer", plaintext);
        using var patRejected = await client.SendAsync(patOnTokenMgmt);
        Assert.Equal(HttpStatusCode.Unauthorized, patRejected.StatusCode);

        using var patOnNotebooks = new HttpRequestMessage(HttpMethod.Get, "/api/notebooks");
        patOnNotebooks.Headers.Authorization = new AuthenticationHeaderValue("Bearer", plaintext);
        using var patNotebooksRejected = await client.SendAsync(patOnNotebooks);
        Assert.Equal(HttpStatusCode.Unauthorized, patNotebooksRejected.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            httpContext.Request.Headers.Authorization = $"Bearer {plaintext}";
            var authResult = await httpContext.AuthenticateAsync(PersonalAccessTokenDefaults.AuthenticationScheme);
            Assert.True(authResult.Succeeded);
            Assert.Equal(userId, authResult.Principal!.FindFirst(AuthClaims.Subject)?.Value);
            Assert.Equal(tokenId, authResult.Principal.FindFirst(AuthClaims.TokenId)?.Value);
            var scopes = authResult.Principal.FindAll(AuthClaims.Scope).Select(c => c.Value).ToArray();
            Assert.Contains(AuthClaims.McpReadScope, scopes);
            Assert.Contains(AuthClaims.McpWriteScope, scopes);
            Assert.Contains(AuthClaims.McpManageScope, scopes);
        }

        using var revokeRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/tokens/{tokenId}");
        revokeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        using var revokeResponse = await client.SendAsync(revokeRequest);
        Assert.Equal(HttpStatusCode.NoContent, revokeResponse.StatusCode);

        using var repeatRevokeRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/tokens/{tokenId}");
        repeatRevokeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        using var repeatRevokeResponse = await client.SendAsync(repeatRevokeRequest);
        Assert.Equal(HttpStatusCode.NotFound, repeatRevokeResponse.StatusCode);

        using var listAfterRevoke = new HttpRequestMessage(HttpMethod.Get, "/api/tokens");
        listAfterRevoke.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        using var listAfterResponse = await client.SendAsync(listAfterRevoke);
        using var listAfterDoc = await ReadAsync(listAfterResponse);
        Assert.Single(listAfterDoc.RootElement.EnumerateArray());

        using (var scope = factory.Services.CreateScope())
        {
            var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            httpContext.Request.Headers.Authorization = $"Bearer {plaintext}";
            var authResult = await httpContext.AuthenticateAsync(PersonalAccessTokenDefaults.AuthenticationScheme);
            Assert.False(authResult.Succeeded);
        }
    }

    [Fact]
    public async Task Concurrent_creates_share_the_last_available_slot()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient();
        var userName = $"limit_{Guid.CreateVersion7().ToString("N")[..12]}";
        var email = $"{userName}@example.com";

        using var register = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{email}}","userName":"{{userName}}","password":"Passw0rd!","displayName":"PAT User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        using var registerDoc = await ReadAsync(register);
        var jwt = registerDoc.RootElement.GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        async Task<HttpStatusCode> Create(int index)
        {
            using var response = await client.PostAsync("/api/tokens", Json($$"""{"name":"Token {{index}}"}"""));
            return response.StatusCode;
        }

        for (var i = 0; i < 49; i++)
        {
            Assert.Equal(HttpStatusCode.OK, await Create(i));
        }

        var results = await Task.WhenAll(Create(49), Create(50), Create(51));
        Assert.Single(results, status => status == HttpStatusCode.OK);
        Assert.Equal(2, results.Count(status => status == HttpStatusCode.Conflict));
        using var list = await client.GetAsync("/api/tokens");
        using var items = await ReadAsync(list);
        Assert.Equal(50, items.RootElement.GetArrayLength());
    }

    private static StringContent Json(string payload) => new(payload, Encoding.UTF8, "application/json");

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text);
    }
}
