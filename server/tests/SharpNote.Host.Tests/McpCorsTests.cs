using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SharpNote.Host.Tests;

public sealed class McpCorsTests
{
    private const string Origin = "https://client.example.com";

    [Fact]
    public async Task Mcp_preflight_allows_transport_headers_for_configured_origins()
    {
        const string headers = "authorization,content-type,accept,mcp-session-id,mcp-protocol-version,last-event-id,mcp-method,mcp-name";
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = Preflight("/mcp", Origin, "POST", headers);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(Origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("POST", Assert.Single(Tokens(response, "Access-Control-Allow-Methods")));
        var allowed = Tokens(response, "Access-Control-Allow-Headers");
        Assert.All(headers.Split(','), header => Assert.Contains(header, allowed, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Mcp_preflight_omits_allow_origin_for_unconfigured_origins()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = Preflight("/mcp", "https://other.example.com", "POST", "mcp-session-id");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Api_preflight_does_not_allow_mcp_headers()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = Preflight("/api/notebooks/public", Origin, "GET", "mcp-session-id,mcp-protocol-version,last-event-id");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        var allowed = Tokens(response, "Access-Control-Allow-Headers");
        Assert.DoesNotContain("mcp-session-id", allowed, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("mcp-protocol-version", allowed, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("last-event-id", allowed, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Mcp_challenge_exposes_session_and_authentication_headers_to_the_browser()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Headers.Add("Origin", Origin);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(Origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        var exposed = Tokens(response, "Access-Control-Expose-Headers");
        Assert.Contains("Mcp-Session-Id", exposed, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("WWW-Authenticate", exposed, StringComparer.OrdinalIgnoreCase);
    }

    private static WebApplicationFactory<Program> CreateFactory() =>
        new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting("Cors:AllowedOrigins:0", Origin));

    private static HttpRequestMessage Preflight(string path, string origin, string method, string headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", headers);
        return request;
    }

    private static string[] Tokens(HttpResponseMessage response, string name) =>
        string.Join(',', response.Headers.GetValues(name)).Split(',', StringSplitOptions.TrimEntries);
}
