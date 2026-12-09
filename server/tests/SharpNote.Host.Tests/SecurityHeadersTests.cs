using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace SharpNote.Host.Tests;

public class SecurityHeadersTests
{
    [Theory]
    [InlineData("/api", false, true)]
    [InlineData("", true, false)]
    public async Task Deployment_prefixes_replace_the_defaults(string prefixes, bool apiHasCsp, bool apiHasNoStore)
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder =>
            builder.UseSetting("SecurityHeaders:CspExcludedPrefixes", prefixes).UseSetting("SecurityHeaders:NoStorePrefixes", prefixes)
        );
        using var client = factory.CreateClient();
        using var api = await client.GetAsync("/api/auth/me");
        using var openApi = await client.GetAsync("/openapi/v1.json");
        using var other = await client.GetAsync("/health/nonexistent");

        Assert.Equal(apiHasCsp, api.Headers.Contains(HeaderNames.ContentSecurityPolicy));
        Assert.Equal(apiHasNoStore, api.Headers.CacheControl?.NoStore == true);
        Assert.True(openApi.Headers.Contains(HeaderNames.ContentSecurityPolicy));
        Assert.False(other.Headers.CacheControl?.NoStore == true);
    }

    [Theory]
    [InlineData("CspExcludedPrefixes", "docs")]
    [InlineData("NoStorePrefixes", "/api,,/health")]
    [InlineData("NoStorePrefixes:0", "/indexed")]
    public void Invalid_prefix_configuration_is_rejected_at_startup(string key, string value)
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting($"SecurityHeaders:{key}", value));
        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("SecurityHeaders:", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("default-src 'none'\r\ninvalid")]
    public void Invalid_header_value_is_rejected_at_startup(string policy)
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder =>
            builder.UseSetting("SecurityHeaders:ContentSecurityPolicy", policy)
        );
        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("SecurityHeaders:ContentSecurityPolicy", error.Message);
    }
}
