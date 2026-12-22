using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using SharpNote.Application.Auth;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Tests;

public class AuthEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Register_me_refresh_logout_and_login_work_end_to_end()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient();
        var userName = $"usr_{Guid.CreateVersion7().ToString("N")[..12]}";
        var email = $"{userName}@example.com";

        using var register = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{email}}","userName":"{{userName}}","password":"Passw0rd!","displayName":"User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        Assert.True(register.Headers.CacheControl?.NoStore);
        using var registerDoc = await ReadAsync(register);
        var sessionId = registerDoc.RootElement.GetProperty("sessionId").GetString()!;
        var accessToken = registerDoc.RootElement.GetProperty("accessToken").GetString()!;
        var refreshToken = registerDoc.RootElement.GetProperty("refreshToken").GetString()!;
        Assert.True(registerDoc.RootElement.GetProperty("user").TryGetProperty("createdAtUtc", out _));
        Assert.Equal(sessionId, new JsonWebTokenHandler().ReadJsonWebToken(accessToken).GetClaim(AuthClaims.SessionId).Value);

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var me = await client.SendAsync(meRequest);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var meDoc = await ReadAsync(me);
        Assert.Equal(userName, meDoc.RootElement.GetProperty("userName").GetString());
        Assert.True(meDoc.RootElement.TryGetProperty("createdAtUtc", out _));

        using var refresh = await client.PostAsync("/api/auth/refresh", Json($$"""{"refreshToken":"{{refreshToken}}"}"""));
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        using var refreshDoc = await ReadAsync(refresh);
        var rotatedRefresh = refreshDoc.RootElement.GetProperty("refreshToken").GetString()!;
        var rotatedAccess = refreshDoc.RootElement.GetProperty("accessToken").GetString()!;
        Assert.Equal(sessionId, refreshDoc.RootElement.GetProperty("sessionId").GetString());
        Assert.Equal(sessionId, new JsonWebTokenHandler().ReadJsonWebToken(rotatedAccess).GetClaim(AuthClaims.SessionId).Value);
        Assert.NotEqual(refreshToken, rotatedRefresh);

        using var secondLogin = await client.PostAsync(
            "/api/auth/login",
            Json($$"""{"identifier":"{{userName}}","password":"Passw0rd!"}""")
        );
        Assert.Equal(HttpStatusCode.OK, secondLogin.StatusCode);
        using var secondLoginDoc = await ReadAsync(secondLogin);
        var secondSessionId = secondLoginDoc.RootElement.GetProperty("sessionId").GetString()!;
        var secondRefresh = secondLoginDoc.RootElement.GetProperty("refreshToken").GetString()!;
        Assert.NotEqual(sessionId, secondSessionId);

        using var logout = await client.PostAsync("/api/auth/logout", Json($$"""{"refreshToken":"{{rotatedRefresh}}"}"""));
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var refreshAfterLogout = await client.PostAsync("/api/auth/refresh", Json($$"""{"refreshToken":"{{rotatedRefresh}}"}"""));
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogout.StatusCode);

        using var secondRefreshAfterFirstLogout = await client.PostAsync(
            "/api/auth/refresh",
            Json($$"""{"refreshToken":"{{secondRefresh}}"}""")
        );
        Assert.Equal(HttpStatusCode.OK, secondRefreshAfterFirstLogout.StatusCode);
    }

    [Fact]
    public async Task Cors_headers_are_emitted_for_configured_origins_and_omitted_for_others()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder =>
            builder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:4200")
        );
        using var client = factory.CreateClient();

        using var allowed = new HttpRequestMessage(HttpMethod.Options, "/api/notebooks/public");
        allowed.Headers.Add("Origin", "http://localhost:4200");
        allowed.Headers.Add("Access-Control-Request-Method", "GET");
        using var allowedResponse = await client.SendAsync(allowed);
        Assert.Equal("http://localhost:4200", allowedResponse.Headers.GetValues("Access-Control-Allow-Origin").Single());

        using var blocked = new HttpRequestMessage(HttpMethod.Options, "/api/notebooks/public");
        blocked.Headers.Add("Origin", "https://evil.example.com");
        blocked.Headers.Add("Access-Control-Request-Method", "GET");
        using var blockedResponse = await client.SendAsync(blocked);
        Assert.False(blockedResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public void Empty_forwarded_headers_known_networks_fails_startup()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder =>
            builder.UseSetting("ForwardedHeaders:KnownNetworks:0", "invalid-cidr")
        );

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public void Production_startup_rejects_missing_cors_and_wildcard_hosts()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Jwt:SigningKey", ApiFactory.SigningKey);
            builder.UseSetting("AccessCodeEncryption:Key", ApiFactory.AccessCodeEncryptionKey);
            builder.UseSetting("AccessCodeEncryption:KeyId", "default");
            builder.UseSetting("MediaUploadTicket:Key", ApiFactory.MediaUploadTicketKey);
            builder.UseSetting(
                "ConnectionStrings:SharpNote",
                "Host=localhost;Port=5432;Database=sharpnote_tests;Username=sharpnote;Password=sharpnote_dev_password"
            );
            builder.UseSetting("AllowedHosts", "*");
            builder.UseSetting("OAuth:PublicBaseUrl", "https://note.example.com");
            builder.UseSetting("OAuth:WebBaseUrl", "https://note.example.com");
            builder.UseSetting("Media:Endpoint", "https://test.r2.cloudflarestorage.com");
            builder.UseSetting("Media:Bucket", "test-bucket");
            builder.UseSetting("Media:AccessKeyId", "test-ak");
            builder.UseSetting("Media:SecretAccessKey", "test-sk");
        });

        Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
    }

    [Fact]
    public async Task GlobalExceptionHandler_marks_client_disconnects_as_499()
    {
        using var factory = new ApiFactory();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var context = new DefaultHttpContext { RequestServices = factory.Services, RequestAborted = cts.Token };
        context.Response.Body = new MemoryStream();

        var writer = factory.Services.GetRequiredService<IProblemResponseWriter>();
        var handled = await new GlobalExceptionHandler(writer, NullLogger<GlobalExceptionHandler>.Instance).TryHandleAsync(
            context,
            new OperationCanceledException(cts.Token),
            CancellationToken.None
        );

        Assert.True(handled);
        Assert.Equal(499, context.Response.StatusCode);
    }

    [Fact]
    public async Task OpenApi_document_applies_bearer_security_only_to_protected_operations()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = await ReadAsync(response);
        var paths = doc.RootElement.GetProperty("paths");

        var meGet = paths.GetProperty("/api/auth/me").GetProperty("get");
        var meSecurity = meGet.GetProperty("security");
        Assert.Contains(meSecurity.EnumerateArray(), entry => entry.TryGetProperty("Bearer", out _));

        var loginPost = paths.GetProperty("/api/auth/login").GetProperty("post");
        Assert.False(loginPost.TryGetProperty("security", out _));

        var publicGet = paths.GetProperty("/api/notebooks/public").GetProperty("get");
        Assert.False(publicGet.TryGetProperty("security", out _));
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
