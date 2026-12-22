using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Host.Tests;

public sealed class NotebookSharingDatabase : IAsyncLifetime
{
    private const string DefaultAdminConnectionString =
        "Host=localhost;Port=5432;Username=sharpnote;Password=sharpnote_dev_password;Timeout=3";

    private readonly string _connectionString = BuildConnectionString();

    private Exception? _failure;

    public SharpNoteDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SharpNoteDbContext>().UseNpgsql(_connectionString).Options);

    public ValueTask InitializeAsync() => InitializeAsync(applyMigrations: true);

    internal async ValueTask InitializeAsync(bool applyMigrations)
    {
        if (!await CanConnectToServerAsync())
        {
            return;
        }

        await using var context = CreateContext();
        if (applyMigrations)
        {
            await context.Database.MigrateAsync();
        }
        else
        {
            await context.GetService<IRelationalDatabaseCreator>().CreateAsync();
        }
    }

    private async Task<bool> CanConnectToServerAsync()
    {
        var probeBuilder = new NpgsqlConnectionStringBuilder(_connectionString) { Database = "postgres" };
        try
        {
            await using var connection = new NpgsqlConnection(probeBuilder.ConnectionString);
            await connection.OpenAsync();
            return true;
        }
        catch (Exception exception) when (exception.GetBaseException() is SocketException or TimeoutException)
        {
            _failure = exception;
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_failure is not null)
        {
            return;
        }

        try
        {
            NpgsqlConnection.ClearAllPools();
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }
        catch (NpgsqlException) { }
    }

    public void SkipIfUnavailable()
    {
        if (_failure is not null)
        {
            if (
                string.Equals(
                    Environment.GetEnvironmentVariable("SHARPNOTE_REQUIRE_TEST_POSTGRES"),
                    "true",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                Assert.Fail($"PostgreSQL is required in this environment but unavailable: {_failure.Message}");
            }

            Assert.Skip($"PostgreSQL is not available: {_failure.Message}");
        }
    }

    public NotebookSharingHost NewHost(bool registrationEnabled = false) => new(_connectionString, registrationEnabled);

    private static string BuildConnectionString()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("SHARPNOTE_TEST_POSTGRES");
        var builder = new NpgsqlConnectionStringBuilder(
            string.IsNullOrWhiteSpace(baseConnectionString) ? DefaultAdminConnectionString : baseConnectionString
        )
        {
            Database = $"sharpnote_host_tests_{Guid.CreateVersion7():N}",
        };
        return builder.ConnectionString;
    }
}

public sealed class NotebookSharingHost(string connectionString, bool registrationEnabled) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:RegistrationEnabled", registrationEnabled.ToString());
        builder.UseSetting("Jwt:SigningKey", ApiFactory.SigningKey);
        builder.UseSetting("AccessCodeEncryption:Key", ApiFactory.AccessCodeEncryptionKey);
        builder.UseSetting("AccessCodeEncryption:KeyId", "default");
        builder.UseSetting("MediaUploadTicket:Key", ApiFactory.MediaUploadTicketKey);
        builder.UseSetting("ConnectionStrings:SharpNote", connectionString);
        builder.UseSetting("OAuth:PublicBaseUrl", "https://note.example.com");
        builder.UseSetting("OAuth:WebBaseUrl", "https://note.example.com");
        builder.UseSetting("Media:Endpoint", "https://test.r2.cloudflarestorage.com");
        builder.UseSetting("Media:Bucket", "test-bucket");
        builder.UseSetting("Media:AccessKeyId", "test-ak");
        builder.UseSetting("Media:SecretAccessKey", "test-sk");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<SharpNoteDbContext>>();
            services.RemoveAll<SharpNoteDbContext>();
            services.AddDbContext<SharpNoteDbContext>(options => options.UseNpgsql(connectionString));
        });
    }
}

public class NotebookSharingEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Owner_issues_rotates_and_disables_access_code_used_on_ordinary_get()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug);

        using var anonymousBefore = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, anonymousBefore.StatusCode);

        var firstCode = await IssueAsync(client, notebookId, ownerId);

        using var status = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/access-code", ownerId);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        Assert.True(status.Headers.CacheControl?.NoStore);
        using var statusBody = await ReadAsync(status);
        Assert.True(statusBody.RootElement.GetProperty("isEnabled").GetBoolean());
        Assert.Equal(firstCode, statusBody.RootElement.GetProperty("code").GetString());

        using var unlocked = await GetByUrlAsync(client, ownerName, slug, firstCode);
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        Assert.True(unlocked.Headers.CacheControl?.NoStore);
        using var unlockedBody = await ReadAsync(unlocked);
        Assert.Equal("access-code", unlockedBody.RootElement.GetProperty("accessKind").GetString());
        Assert.False(unlockedBody.RootElement.TryGetProperty("role", out _));

        // Direct ungrouped header also works
        using var unlockedCanonical = await GetByUrlAsync(client, ownerName, slug, firstCode.Replace("-", string.Empty));
        Assert.Equal(HttpStatusCode.OK, unlockedCanonical.StatusCode);

        // Rotate invalidates old code
        var rotatedCode = await IssueAsync(client, notebookId, ownerId);
        Assert.NotEqual(firstCode, rotatedCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetByUrlAsync(client, ownerName, slug, firstCode)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetByUrlAsync(client, ownerName, slug, rotatedCode)).StatusCode);

        // Disable stops code reads
        using var disabled = await SendAsync(client, HttpMethod.Delete, $"/api/notebooks/{notebookId}/access-code", ownerId);
        Assert.Equal(HttpStatusCode.NoContent, disabled.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetByUrlAsync(client, ownerName, slug, rotatedCode)).StatusCode);

        // Old standalone verification POST endpoint no longer exists
        using var oldVerify = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/by-url/{ownerName}/{slug}/access-code",
            null,
            $$"""{"code":"{{rotatedCode}}"}"""
        );
        Assert.True(oldVerify.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task Direct_share_grants_immediate_read_only_access_without_invitations()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var (readerName, readerId) = NewUser("reader");
        var (_, strangerId) = NewUser("stranger");
        var slug = Unique("shared");
        var notebookId = CreateNotebook(ownerId, slug);
        var byUrl = $"/api/notebooks/by-url/{ownerName}/{slug}";

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, byUrl, readerId)).StatusCode);

        // Unknown username fails without storing a grant
        using var unknown = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/shares",
            ownerId,
            """{"recipient":"no_such_user_xyz"}"""
        );
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        // Registered user gets immediate read access
        using var grant = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/shares",
            ownerId,
            $$"""{"recipient":"{{readerName}}"}"""
        );
        Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        using var grantBody = await ReadAsync(grant);
        Assert.Equal(readerName, grantBody.RootElement.GetProperty("recipient").GetString());
        Assert.False(grantBody.RootElement.TryGetProperty("role", out _));
        Assert.False(grantBody.RootElement.TryGetProperty("isPending", out _));

        // Duplicate share is idempotent
        using var duplicate = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/shares",
            ownerId,
            $$"""{"recipient":"{{readerName}}"}"""
        );
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);

        // Reader sees it in shared list immediately
        using var sharedList = await SendAsync(client, HttpMethod.Get, "/api/notebooks/shared", readerId);
        Assert.Equal(HttpStatusCode.OK, sharedList.StatusCode);
        using var sharedListBody = await ReadAsync(sharedList);
        var sharedItem = Assert.Single(sharedListBody.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(notebookId, sharedItem.GetProperty("id").GetGuid());
        Assert.False(sharedItem.TryGetProperty("isPinned", out _));

        // Reader gets accessKind = shared, cannot write/manage/pin
        using var readerRead = await SendAsync(client, HttpMethod.Get, byUrl, readerId);
        Assert.Equal(HttpStatusCode.OK, readerRead.StatusCode);
        using var readBody = await ReadAsync(readerRead);
        Assert.Equal("shared", readBody.RootElement.GetProperty("accessKind").GetString());

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await SendAsync(client, HttpMethod.Put, $"/api/notebooks/{notebookId}", readerId, """{"title":"No"}""")).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await SendAsync(client, HttpMethod.Put, $"/api/notebooks/{notebookId}/pin", readerId, """{"isPinned":true}""")).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/access-code", readerId)).StatusCode
        );

        // Stranger still denied
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, byUrl, strangerId)).StatusCode);

        // Publishing makes read accessKind public while preserving shared list membership
        Assert.Equal(
            HttpStatusCode.OK,
            (
                await SendAsync(client, HttpMethod.Put, $"/api/notebooks/{notebookId}/visibility", ownerId, """{"visibility":"public"}""")
            ).StatusCode
        );
        using var pubRead = await SendAsync(client, HttpMethod.Get, byUrl, readerId);
        using var pubReadBody = await ReadAsync(pubRead);
        Assert.Equal("public", pubReadBody.RootElement.GetProperty("accessKind").GetString());

        // Switching back to private restores shared read
        Assert.Equal(
            HttpStatusCode.OK,
            (
                await SendAsync(client, HttpMethod.Put, $"/api/notebooks/{notebookId}/visibility", ownerId, """{"visibility":"private"}""")
            ).StatusCode
        );
        using var backToShared = await SendAsync(client, HttpMethod.Get, byUrl, readerId);
        using var backBody = await ReadAsync(backToShared);
        Assert.Equal("shared", backBody.RootElement.GetProperty("accessKind").GetString());

        // Leave removes only caller's grant
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/shares/leave", readerId)).StatusCode
        );
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, byUrl, readerId)).StatusCode);
    }

    [Fact]
    public async Task Trashing_revokes_shares_and_codes_and_restore_stays_private()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var (readerName, readerId) = NewUser("reader");
        var slug = Unique("trash");
        var notebookId = CreateNotebook(ownerId, slug);
        var byUrl = $"/api/notebooks/by-url/{ownerName}/{slug}";

        var code = await IssueAsync(client, notebookId, ownerId);
        Assert.Equal(
            HttpStatusCode.OK,
            (
                await SendAsync(
                    client,
                    HttpMethod.Post,
                    $"/api/notebooks/{notebookId}/shares",
                    ownerId,
                    $$"""{"recipient":"{{readerName}}"}"""
                )
            ).StatusCode
        );

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/trash", ownerId)).StatusCode
        );
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, byUrl, ownerId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, byUrl, readerId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetByUrlAsync(client, ownerName, slug, code)).StatusCode);

        using var restored = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/restore", ownerId);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        using var restoredBody = await ReadAsync(restored);
        Assert.Equal("private", restoredBody.RootElement.GetProperty("visibility").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, byUrl, readerId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetByUrlAsync(client, ownerName, slug, code)).StatusCode);
    }

    private static string Unique(string prefix) => $"{prefix}-{Guid.CreateVersion7().ToString("N")[..12]}";

    private (string UserName, Guid UserId) NewUser(string prefix)
    {
        var userName = Unique(prefix);

        using var context = database.CreateContext();
        var user = User.Create(userName, $"{userName}@example.com", userName, "hashed:Passw0rd!", DateTimeOffset.UnixEpoch);
        context.Users.Add(user);
        context.SaveChanges();

        return (userName, user.Id);
    }

    private Guid CreateNotebook(Guid ownerId, string slug, bool isPublic = false)
    {
        using var context = database.CreateContext();
        var notebook = Notebook.Create(ownerId, slug, null, null, slug, DateTimeOffset.UnixEpoch);

        if (isPublic)
        {
            notebook.ChangeVisibility(NotebookVisibility.Public, DateTimeOffset.UnixEpoch);
        }

        context.Notebooks.Add(notebook);
        context.SaveChanges();

        return notebook.Id;
    }

    private static async Task<string> IssueAsync(HttpClient client, Guid notebookId, Guid ownerId)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/access-code", ownerId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadAsync(response);
        return body.RootElement.GetProperty("code").GetString()!;
    }

    private static Task<HttpResponseMessage> GetByUrlAsync(HttpClient client, string userName, string slug, string? code) =>
        client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/notebooks/by-url/{userName}/{slug}")
            {
                Headers = { { "X-Notebook-Code", code ?? string.Empty } },
            }
        );

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        Guid? asUser,
        string? json = null
    )
    {
        using var request = new HttpRequestMessage(method, url);
        if (asUser is { } userId)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(userId));
        }
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        return await client.SendAsync(request);
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static string Token(Guid userId)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey));
        return new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = "SharpNote",
                Audience = "SharpNote",
                Subject = new ClaimsIdentity([new Claim("sub", userId.ToString())]),
                IssuedAt = DateTime.UtcNow.AddMinutes(-1),
                Expires = DateTime.UtcNow.AddMinutes(10),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            }
        );
    }
}
