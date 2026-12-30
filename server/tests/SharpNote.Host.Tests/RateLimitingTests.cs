using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Host.Controllers;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Tests;

public class RateLimitingTests
{
    [Theory]
    [InlineData(nameof(AuthController.Register))]
    [InlineData(nameof(AuthController.Login))]
    public void Auth_endpoints_use_the_auth_policy(string action)
    {
        var method = typeof(AuthController).GetMethod(action);

        var attribute = Assert.Single(method!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), inherit: true));

        Assert.Equal(RateLimiterExtensions.AuthPolicy, ((EnableRateLimitingAttribute)attribute).PolicyName);
    }

    [Theory]
    [InlineData(typeof(AuthController), nameof(AuthController.Refresh))]
    [InlineData(typeof(AuthController), nameof(AuthController.Logout))]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.Share))]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.RevokeShare))]
    [InlineData(typeof(SearchController), nameof(SearchController.Search))]
    public void Non_login_endpoints_are_not_rate_limited(Type controller, string action)
    {
        var method = controller.GetMethod(action);

        Assert.Empty(method!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), inherit: true));
    }

    [Fact]
    public async Task Exceeding_default_login_limit_from_one_address_is_rejected()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        for (var attempt = 1; attempt <= 20; attempt++)
        {
            using var allowed = await client.PostAsync("/api/auth/login", InvalidBody());
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        using var rejected = await client.PostAsync("/api/auth/login", InvalidBody());

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
        Assert.True(rejected.Headers.Contains("Retry-After"));

        using var body = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
        Assert.Equal("too_many_requests", body.RootElement.GetProperty("code").GetString());
        Assert.Equal(429, body.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Rotating_bearer_tokens_does_not_bypass_the_ip_rate_limit_on_auth_endpoints()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        for (var attempt = 1; attempt <= 20; attempt++)
        {
            using var allowed = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = InvalidBody() };
            allowed.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenFor(Guid.CreateVersion7()));
            using var response = await client.SendAsync(allowed);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var blocked = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = InvalidBody() };
        blocked.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenFor(Guid.CreateVersion7()));
        using var rejected = await client.SendAsync(blocked);

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
    }

    [Fact]
    public async Task Configured_auth_permit_limit_overrides_the_default()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:AuthPermitLimit", "1"));
        using var client = factory.CreateClient();

        using var first = await client.PostAsync("/api/auth/login", InvalidBody());
        Assert.NotEqual(HttpStatusCode.TooManyRequests, first.StatusCode);

        using var second = await client.PostAsync("/api/auth/login", InvalidBody());
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
    }

    [Theory]
    [InlineData("AuthPermitLimit", "0")]
    [InlineData("AuthWindowSeconds", "-1")]
    [InlineData("McpPermitLimit", "0")]
    [InlineData("McpWindowSeconds", "-1")]
    public void Non_positive_rate_limit_configuration_is_rejected_at_startup(string key, string value)
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting($"RateLimiting:{key}", value));

        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("RateLimiting", error.Message);
    }

    [Fact]
    public async Task Configured_mcp_permit_limit_rejects_excess_requests_with_429_per_user()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:McpPermitLimit", "2"));
        using var client = factory.CreateClient();
        var firstUserToken = CreateMcpToken(Guid.CreateVersion7());
        var secondUserToken = CreateMcpToken(Guid.CreateVersion7());

        HttpRequestMessage CreateMcpRequest(string token)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = InvalidBody() };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return req;
        }

        using var first = await client.SendAsync(CreateMcpRequest(firstUserToken));
        Assert.NotEqual(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, first.StatusCode);

        using var second = await client.SendAsync(CreateMcpRequest(firstUserToken));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, second.StatusCode);

        using var third = await client.SendAsync(CreateMcpRequest(firstUserToken));
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal("application/problem+json", third.Content.Headers.ContentType?.MediaType);

        using var otherUserResponse = await client.SendAsync(CreateMcpRequest(secondUserToken));
        Assert.NotEqual(HttpStatusCode.Unauthorized, otherUserResponse.StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, otherUserResponse.StatusCode);
    }

    private static string CreateMcpToken(Guid subject) =>
        CreateToken(
            subject,
            issuer: "https://note.example.com",
            audience: "https://note.example.com/mcp",
            extraClaims: [new Claim("scope", "mcp:read")]
        );

    private static string TokenFor(Guid subject) => CreateToken(subject, issuer: "SharpNote", audience: "SharpNote");

    private static string CreateToken(Guid subject, string issuer, string audience, Claim[]? extraClaims = null)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey));
        var now = DateTime.UtcNow;
        var claims = new List<Claim> { new("sub", subject.ToString()) };
        if (extraClaims is not null)
        {
            claims.AddRange(extraClaims);
        }

        return new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = issuer,
                Audience = audience,
                Subject = new ClaimsIdentity(claims),
                IssuedAt = now,
                Expires = now.AddMinutes(5),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            }
        );
    }

    private static StringContent InvalidBody() => new("{}", Encoding.UTF8, "application/json");
}
