using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Tests;

public class HealthCheckTests
{
    private const string UnreachableDatabase = "Host=127.0.0.1;Port=1;Database=sharpnote;Username=nobody;Password=nobody;Timeout=1";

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
    public async Task Readiness_requires_all_migrations_to_be_applied()
    {
        var database = new NotebookSharingDatabase();
        try
        {
            await database.InitializeAsync(applyMigrations: false);
            database.SkipIfUnavailable();
            using var factory = database.NewHost();
            using var client = factory.CreateClient();
            await using var context = database.CreateContext();

            using var empty = await client.GetAsync(HealthCheckExtensions.ReadyPath);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, empty.StatusCode);
            Assert.Equal("Unhealthy", await empty.Content.ReadAsStringAsync());
            Assert.Empty(await context.Database.GetAppliedMigrationsAsync());

            var initialMigration = context.Database.GetMigrations().First();
            await context.GetService<IMigrator>().MigrateAsync(initialMigration);
            using var partial = await client.GetAsync(HealthCheckExtensions.ReadyPath);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, partial.StatusCode);
            Assert.Equal([initialMigration], await context.Database.GetAppliedMigrationsAsync());

            await context.Database.MigrateAsync();
            using var ready = await client.GetAsync(HealthCheckExtensions.ReadyPath);
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
            Assert.Equal("Healthy", await ready.Content.ReadAsStringAsync());
        }
        finally
        {
            await database.DisposeAsync();
        }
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
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder
                .UseSetting("Jwt:SigningKey", ApiFactory.SigningKey)
                .UseSetting("AccessCodeEncryption:Key", ApiFactory.AccessCodeEncryptionKey)
                .UseSetting("AccessCodeEncryption:KeyId", "default")
                .UseSetting("MediaUploadTicket:Key", ApiFactory.MediaUploadTicketKey)
                .UseSetting("ConnectionStrings:SharpNote", connectionString)
                .UseSetting("OAuth:PublicBaseUrl", "https://note.example.com")
                .UseSetting("OAuth:WebBaseUrl", "https://note.example.com")
                .UseSetting("Media:Endpoint", "https://test.r2.cloudflarestorage.com")
                .UseSetting("Media:Bucket", "test-bucket")
                .UseSetting("Media:AccessKeyId", "test-ak")
                .UseSetting("Media:SecretAccessKey", "test-sk")
                .UseSetting("HealthChecks:ReadyTimeoutSeconds", readyTimeoutSeconds);
    }
}
