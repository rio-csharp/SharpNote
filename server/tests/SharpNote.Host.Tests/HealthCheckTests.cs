using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using SharpNote.Host.Hosting;
using System.Net;

namespace SharpNote.Host.Tests;

public class HealthCheckTests
{
    private const string UnreachableDatabase = "Server=127.0.0.1,1;Database=SharpNote;User Id=nobody;Password=nobody;Connect Timeout=1;TrustServerCertificate=True";

    [Fact]
    public async Task Liveness_does_not_touch_the_database()
    {
        using var factory = new HealthApiFactory(UnreachableDatabase);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(HealthCheckExtensions.LivePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Readiness_reports_unavailable_when_the_database_is_unreachable()
    {
        using var factory = new HealthApiFactory(UnreachableDatabase);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(HealthCheckExtensions.ReadyPath);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Readiness_does_not_disclose_why_it_failed()
    {
        using var factory = new HealthApiFactory(UnreachableDatabase);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(HealthCheckExtensions.ReadyPath);
        var body = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("127.0.0.1", body);
        Assert.DoesNotContain("database", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Probes_are_anonymous()
    {
        using var factory = new HealthApiFactory(UnreachableDatabase);
        using var client = factory.CreateClient();

        using var live = await client.GetAsync(HealthCheckExtensions.LivePath);
        using var ready = await client.GetAsync(HealthCheckExtensions.ReadyPath);

        Assert.NotEqual(HttpStatusCode.Unauthorized, live.StatusCode);
        Assert.NotEqual(HttpStatusCode.Unauthorized, ready.StatusCode);
    }

    [Fact]
    public async Task Probes_are_excluded_from_rate_limiting()
    {
        using var factory = new HealthApiFactory(UnreachableDatabase);
        using var client = factory.CreateClient();

        for (var attempt = 0; attempt < 15; attempt++)
        {
            using var response = await client.GetAsync(HealthCheckExtensions.LivePath);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public void A_non_positive_ready_timeout_fails_startup()
    {
        using var factory = new HealthApiFactory(UnreachableDatabase, readyTimeoutSeconds: "0");

        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("'HealthChecks:ReadyTimeoutSeconds' must be positive.", error.Message);
    }

    private sealed class HealthApiFactory(string connectionString, string readyTimeoutSeconds = "5") : WebApplicationFactory<Program>
    {
        // Program.cs reads the connection string while building the service collection, which happens
        // before the host factory's own configuration callbacks run, so it has to come from the environment.
        static HealthApiFactory()
        {
            Environment.SetEnvironmentVariable("Jwt__SigningKey", "integration-test-signing-key-long-enough-to-pass");
            Environment.SetEnvironmentVariable("AccessCodeEncryption__Key", ApiFactory.AccessCodeEncryptionKey);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
            => builder.UseSetting("ConnectionStrings:SharpNote", connectionString)
                .UseSetting("HealthChecks:ReadyTimeoutSeconds", readyTimeoutSeconds);
    }
}
