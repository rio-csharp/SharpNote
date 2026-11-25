using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Host.Controllers;
using SharpNote.Host.Hosting;
using System.Net;
using System.Text;
using System.Text.Json;

namespace SharpNote.Host.Tests;

public class RateLimitingTests
{
    [Theory]
    [InlineData(nameof(AuthController.Register))]
    [InlineData(nameof(AuthController.Login))]
    [InlineData(nameof(AuthController.Refresh))]
    [InlineData(nameof(AuthController.Logout))]
    public void Auth_endpoints_use_the_auth_policy(string action)
    {
        var method = typeof(AuthController).GetMethod(action);

        var attribute = Assert.Single(method!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), inherit: true));

        Assert.Equal(RateLimiterExtensions.AuthPolicy, ((EnableRateLimitingAttribute)attribute).PolicyName);
    }

    [Theory]
    [InlineData(nameof(NotebooksController.Share))]
    [InlineData(nameof(NotebooksController.RevokeShare))]
    public void Notebook_share_endpoints_use_the_share_policy(string action)
    {
        var method = typeof(NotebooksController).GetMethod(action);

        var attribute = Assert.Single(method!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), inherit: true));

        Assert.Equal(RateLimiterExtensions.SharePolicy, ((EnableRateLimitingAttribute)attribute).PolicyName);
    }

    [Fact]
    public async Task The_eleventh_login_attempt_from_one_address_is_rejected()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        for (var attempt = 1; attempt <= 10; attempt++)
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

    private static StringContent InvalidBody() => new("{}", Encoding.UTF8, "application/json");
}
