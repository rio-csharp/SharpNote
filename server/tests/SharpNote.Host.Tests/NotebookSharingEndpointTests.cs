using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;
using SharpNote.Infrastructure.Persistence;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Xunit.Sdk;

namespace SharpNote.Host.Tests;

/// <summary>
/// One throwaway database for the whole test class: migrated when the class starts, dropped when the last
/// test has run. Every test gets its own host, which keeps the rate limiter partitions independent.
/// </summary>
public sealed class NotebookSharingDatabase : IAsyncLifetime
{
    private readonly string _connectionString =
        $"Server=(localdb)\\MSSQLLocalDB;Database=SharpNoteHostNotebookTests_{Guid.CreateVersion7():N};Trusted_Connection=True;TrustServerCertificate=True";

    private Exception? _failure;

    public SharpNoteDbContext CreateContext()
        => new(new DbContextOptionsBuilder<SharpNoteDbContext>().UseSqlServer(_connectionString).Options, new AccessCodeProtector(Options.Create(new AccessCodeEncryptionOptions { Key = ApiFactory.AccessCodeEncryptionKey })));

    public Task InitializeAsync()
    {
        try
        {
            using var context = CreateContext();
            context.Database.Migrate();
        }
        catch (Exception exception) when (exception is SqlException or InvalidOperationException)
        {
            _failure = exception;
        }

        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_failure is not null)
        {
            return;
        }

        try
        {
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }
        catch (SqlException)
        {
        }
    }

    public void SkipIfUnavailable()
    {
        if (_failure is not null)
        {
            throw SkipException.ForSkip($"SQL Server LocalDB is not available: {_failure.Message}");
        }
    }

    public NotebookSharingHost NewHost() => new(_connectionString);
}

public sealed class NotebookSharingHost(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:RegistrationEnabled", bool.FalseString);
        builder.UseSetting("Jwt:SigningKey", ApiFactory.SigningKey);
        builder.UseSetting("AccessCodeEncryption:Key", ApiFactory.AccessCodeEncryptionKey);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<SharpNoteDbContext>>();
            services.RemoveAll<SharpNoteDbContext>();
            services.AddDbContext<SharpNoteDbContext>(options => options.UseSqlServer(connectionString));
        });
    }
}

public class NotebookSharingEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task The_owner_issues_a_code_and_an_anonymous_caller_unlocks_the_notebook()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug);

        using var anonymousBefore = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, anonymousBefore.StatusCode);
        Assert.Equal("notebook_not_found", await CodeAsync(anonymousBefore));

        using var issued = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/access-code", ownerId);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        Assert.True(issued.Headers.CacheControl?.NoStore);

        using var issuedBody = await ReadAsync(issued);
        var code = issuedBody.RootElement.GetProperty("code").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(code));
        Assert.False(issuedBody.RootElement.TryGetProperty("hash", out _));

        using var status = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/access-code", ownerId);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        Assert.True(status.Headers.CacheControl?.NoStore);
        using var statusBody = await ReadAsync(status);
        Assert.True(statusBody.RootElement.GetProperty("isEnabled").GetBoolean());
        Assert.Equal(code, statusBody.RootElement.GetProperty("code").GetString());

        var grant = await VerifyAsync(client, ownerName, slug, code);
        Assert.Null(grant.Error);
        Assert.Equal(HttpStatusCode.NoContent, grant.Status);

        using var unlocked = await GetByUrlAsync(client, ownerName, slug, code);
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        Assert.True(unlocked.Headers.CacheControl?.NoStore);

        using var unlockedBody = await ReadAsync(unlocked);
        Assert.Equal(notebookId, unlockedBody.RootElement.GetProperty("id").GetGuid());
        Assert.Equal("private", unlockedBody.RootElement.GetProperty("visibility").GetString());
        Assert.Equal("access-code", unlockedBody.RootElement.GetProperty("access").GetString());

        using var withoutCode = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, withoutCode.StatusCode);
    }

    [Fact]
    public async Task Rotating_the_code_invalidates_the_old_code()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug);

        var firstCode = await IssueAsync(client, notebookId, ownerId);
        var grant = await VerifyAsync(client, ownerName, slug, firstCode);
        Assert.True((await GetByUrlAsync(client, ownerName, slug, firstCode)).IsSuccessStatusCode);

        var rotatedCode = await IssueAsync(client, notebookId, ownerId);

        using var revoked = await GetByUrlAsync(client, ownerName, slug, firstCode);
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
        Assert.NotEqual(firstCode, rotatedCode);

        var rotatedGrant = await VerifyAsync(client, ownerName, slug, rotatedCode);
        Assert.Null(rotatedGrant.Error);
        using var unlocked = await GetByUrlAsync(client, ownerName, slug, rotatedCode);
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
    }

    [Fact]
    public async Task Disabling_the_code_refuses_it()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug);

        var code = await IssueAsync(client, notebookId, ownerId);
        var grant = await VerifyAsync(client, ownerName, slug, code);

        using var disabled = await SendAsync(client, HttpMethod.Delete, $"/api/notebooks/{notebookId}/access-code", ownerId);
        Assert.Equal(HttpStatusCode.NoContent, disabled.StatusCode);

        using var revoked = await GetByUrlAsync(client, ownerName, slug, code);
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);

        var refused = await VerifyAsync(client, ownerName, slug, code);
        Assert.Equal("notebook_not_found", refused.Error);
    }

    [Fact]
    public async Task A_code_does_not_open_another_notebook()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var unlockedSlug = Unique("notes");
        var otherSlug = Unique("other");
        var unlockedId = CreateNotebook(ownerId, unlockedSlug);
        CreateNotebook(ownerId, otherSlug);

        var code = await IssueAsync(client, unlockedId, ownerId);
        var grant = await VerifyAsync(client, ownerName, unlockedSlug, code);

        using var other = await GetByUrlAsync(client, ownerName, otherSlug, code);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task A_shared_account_reads_the_notebook_until_the_share_is_revoked()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var (readerName, readerId) = NewUser("reader");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug);

        using var beforeShare = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/by-url/{ownerName}/{slug}", readerId);
        Assert.Equal(HttpStatusCode.NotFound, beforeShare.StatusCode);

        using var shared = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/shares",
            ownerId,
            $$"""{"recipient":"{{readerName}}","role":"read"}""");
        Assert.Equal(HttpStatusCode.OK, shared.StatusCode);
        using var sharedBody = await ReadAsync(shared);
        Assert.Equal(readerName, sharedBody.RootElement.GetProperty("recipient").GetString());

        using var read = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/by-url/{ownerName}/{slug}", readerId);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.True(read.Headers.CacheControl?.NoStore);
        using var readBody = await ReadAsync(read);
        Assert.Equal("shared", readBody.RootElement.GetProperty("access").GetString());

        using var incoming = await SendAsync(client, HttpMethod.Get, "/api/notebooks/shared", readerId);
        Assert.Equal(HttpStatusCode.OK, incoming.StatusCode);
        using var incomingBody = await ReadAsync(incoming);
        Assert.Contains(
            incomingBody.RootElement.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("id").GetGuid() == notebookId && item.GetProperty("role").GetString() == "read");

        using var ownerShares = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/shares", ownerId);
        Assert.Equal(HttpStatusCode.OK, ownerShares.StatusCode);
        using var ownerSharesBody = await ReadAsync(ownerShares);
        Assert.Contains(
            ownerSharesBody.RootElement.EnumerateArray(),
            share => share.GetProperty("recipient").GetString() == readerName);

        using var revoke = await SendAsync(client, HttpMethod.Delete, $"/api/notebooks/{notebookId}/shares/{readerName}", ownerId);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        using var afterRevoke = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/by-url/{ownerName}/{slug}", readerId);
        Assert.Equal(HttpStatusCode.NotFound, afterRevoke.StatusCode);
    }

    [Fact]
    public async Task A_private_notebook_never_appears_in_the_public_catalog()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (_, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug);

        Assert.DoesNotContain(slug, await PublicSlugsAsync(client));

        using var published = await SendAsync(
            client,
            HttpMethod.Put,
            $"/api/notebooks/{notebookId}/visibility",
            ownerId,
            """{"visibility":"public"}""");
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        Assert.Contains(slug, await PublicSlugsAsync(client));
    }

    [Fact]
    public async Task Neither_the_catalog_nor_a_detail_answer_may_be_cached()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        CreateNotebook(ownerId, slug, isPublic: true);

        using var catalog = await client.GetAsync("/api/notebooks/public?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        Assert.True(catalog.Headers.CacheControl?.NoStore);

        using var publicDetail = await client.GetAsync($"/api/notebooks/public/{ownerName}/{slug}");
        Assert.Equal(HttpStatusCode.OK, publicDetail.StatusCode);
        Assert.True(publicDetail.Headers.CacheControl?.NoStore);

        using var byUrlPublic = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{slug}");
        Assert.Equal(HttpStatusCode.OK, byUrlPublic.StatusCode);
        Assert.True(byUrlPublic.Headers.CacheControl?.NoStore);

        using var publicMissing = await client.GetAsync($"/api/notebooks/public/{ownerName}/no-such-slug");
        Assert.Equal(HttpStatusCode.NotFound, publicMissing.StatusCode);
        Assert.True(publicMissing.Headers.CacheControl?.NoStore);

        using var byUrlMissing = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/no-such-slug");
        Assert.Equal(HttpStatusCode.NotFound, byUrlMissing.StatusCode);
        Assert.True(byUrlMissing.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task A_trashed_notebook_is_not_reachable_by_its_url_or_its_code()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug, isPublic: true);

        var code = await IssueAsync(client, notebookId, ownerId);
        var grant = await VerifyAsync(client, ownerName, slug, code);

        using var trashed = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/trash", ownerId);
        Assert.Equal(HttpStatusCode.NoContent, trashed.StatusCode);

        using var viaCode = await GetByUrlAsync(client, ownerName, slug, code);
        Assert.Equal(HttpStatusCode.NotFound, viaCode.StatusCode);

        using var viaPublicRoute = await client.GetAsync($"/api/notebooks/public/{ownerName}/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, viaPublicRoute.StatusCode);

        using var viaCanonicalRoute = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, viaCanonicalRoute.StatusCode);
    }

    [Fact]
    public async Task An_old_slug_is_not_found()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var oldSlug = Unique("old");
        var newSlug = Unique("new");
        var notebookId = CreateNotebook(ownerId, oldSlug);

        using var renamed = await SendAsync(
            client,
            HttpMethod.Put,
            $"/api/notebooks/{notebookId}/slug",
            ownerId,
            $$"""{"slug":"{{newSlug}}"}""");
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

        using var old = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{oldSlug}");
        Assert.Equal(HttpStatusCode.NotFound, old.StatusCode);

        using var current = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/by-url/{ownerName}/{newSlug}", ownerId);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
    }

    [Fact]
    public async Task Only_the_owner_can_manage_shares_and_codes()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (_, ownerId) = NewUser("owner");
        var (_, strangerId) = NewUser("stranger");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug);

        using var issue = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/access-code", strangerId);
        Assert.Equal(HttpStatusCode.NotFound, issue.StatusCode);

        using var share = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/notebooks/{notebookId}/shares",
            strangerId,
            $$"""{"recipient":"{{Unique("someone")}}","role":"read"}""");
        Assert.Equal(HttpStatusCode.NotFound, share.StatusCode);

        using var shares = await SendAsync(client, HttpMethod.Get, $"/api/notebooks/{notebookId}/shares", strangerId);
        Assert.Equal(HttpStatusCode.NotFound, shares.StatusCode);

        using var disable = await SendAsync(client, HttpMethod.Delete, $"/api/notebooks/{notebookId}/access-code", strangerId);
        Assert.Equal(HttpStatusCode.NotFound, disable.StatusCode);
    }

    [Fact]
    public async Task Trashing_revokes_public_access_shares_and_codes_without_restoring_them()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var (readerName, readerId) = NewUser("reader");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug, isPublic: true);
        var notebookUrl = $"/api/notebooks/{notebookId}";
        var publicUrl = $"/api/notebooks/public/{ownerName}/{slug}";
        var byUrl = $"/api/notebooks/by-url/{ownerName}/{slug}";
        var code = await IssueAsync(client, notebookId, ownerId);

        using var share = await SendAsync(client, HttpMethod.Post, $"{notebookUrl}/shares", ownerId, $$"""{"recipient":"{{readerName}}","role":"read"}""");
        using var pending = await SendAsync(client, HttpMethod.Post, $"{notebookUrl}/shares", ownerId, $$"""{"recipient":"{{Unique("pending")}}","role":"read"}""");
        Assert.Equal(HttpStatusCode.OK, share.StatusCode);
        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
        Assert.Contains(slug, await PublicSlugsAsync(client, slug));

        using var trashed = await SendAsync(client, HttpMethod.Post, $"{notebookUrl}/trash", ownerId);
        Assert.Equal(HttpStatusCode.NoContent, trashed.StatusCode);
        Assert.DoesNotContain(slug, await PublicSlugsAsync(client, slug));

        using var trashedPublic = await client.GetAsync(publicUrl);
        using var trashedCode = await SendAsync(client, HttpMethod.Get, $"{notebookUrl}/access-code", ownerId);
        using var trashedShares = await SendAsync(client, HttpMethod.Get, $"{notebookUrl}/shares", ownerId);
        Assert.Equal(HttpStatusCode.NotFound, trashedPublic.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, trashedCode.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, trashedShares.StatusCode);

        using var restored = await SendAsync(client, HttpMethod.Post, $"{notebookUrl}/restore", ownerId);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        using var restoredBody = await ReadAsync(restored);
        Assert.Equal("private", restoredBody.RootElement.GetProperty("visibility").GetString());
        Assert.Equal(slug, restoredBody.RootElement.GetProperty("slug").GetString());
        Assert.DoesNotContain(slug, await PublicSlugsAsync(client, slug));

        using var publicAfterRestore = await client.GetAsync(publicUrl);
        using var formerShare = await SendAsync(client, HttpMethod.Get, byUrl, readerId);
        using var oldCode = await GetByUrlAsync(client, ownerName, slug, code);
        Assert.Equal(HttpStatusCode.NotFound, publicAfterRestore.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, formerShare.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, oldCode.StatusCode);

        await using var context = database.CreateContext();
        Assert.False(await context.NotebookShares.AnyAsync(share => share.NotebookId == notebookId));
        Assert.False(await context.NotebookAccessCodes.AnyAsync(accessCode => accessCode.NotebookId == notebookId));
    }

    [Fact]
    public async Task Every_unauthorized_read_answers_the_same_generic_failure()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        var trashedSlug = Unique("trashed");
        CreateNotebook(ownerId, slug);
        var trashedId = CreateNotebook(ownerId, trashedSlug);
        var code = await IssueAsync(client, trashedId, ownerId);

        using var trashed = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{trashedId}/trash", ownerId);
        Assert.Equal(HttpStatusCode.NoContent, trashed.StatusCode);

        using var privateNotebook = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{slug}");
        using var missingNotebook = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/no-such-slug");
        using var missingOwner = await client.GetAsync($"/api/notebooks/by-url/no-such-owner/{slug}");
        using var trashedNotebook = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{trashedSlug}");

        foreach (var response in new[] { privateNotebook, missingNotebook, missingOwner, trashedNotebook })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("notebook_not_found", await CodeAsync(response));
        }

        var wrongCode = await VerifyAsync(client, ownerName, slug, code);
        var missingCode = await VerifyAsync(client, ownerName, "no-such-slug", code);
        var unknownNotebookCode = await VerifyAsync(client, "no-such-owner", slug, code);

        Assert.Equal("notebook_not_found", wrongCode.Error);
        Assert.Equal("notebook_not_found", missingCode.Error);
        Assert.Equal("notebook_not_found", unknownNotebookCode.Error);
        Assert.NotNull(wrongCode.Error);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task The_eleventh_code_attempt_is_rejected_across_get_and_post(bool useGetForFirstTen, bool useGetForLast)
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost();
        using var client = factory.CreateClient();
        var (ownerName, ownerId) = NewUser("owner");
        var slug = Unique("notes");
        var notebookId = CreateNotebook(ownerId, slug);
        var code = await IssueAsync(client, notebookId, ownerId);

        for (var attempt = 1; attempt <= 10; attempt++)
        {
            using var allowed = await SendCodeAsync(useGetForFirstTen, "ZZZZ-ZZZZ-ZZZZ-ZZZZ");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        using var rejected = await SendCodeAsync(useGetForLast, code);

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.Contains("Retry-After"));
        Assert.Equal("too_many_requests", await CodeAsync(rejected));

        using var withoutCode = await client.GetAsync($"/api/notebooks/by-url/{ownerName}/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, withoutCode.StatusCode);

        Task<HttpResponseMessage> SendCodeAsync(bool useGet, string accessCode)
            => useGet ? GetByUrlAsync(client, ownerName, slug, accessCode) : PostCodeAsync(client, ownerName, slug, accessCode);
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
        var notebook = Notebook.Create(ownerId, slug, null, slug, DateTimeOffset.UnixEpoch);

        if (isPublic)
        {
            notebook.ChangeVisibility(NotebookVisibility.Public, DateTimeOffset.UnixEpoch);
        }

        context.Notebooks.Add(notebook);
        context.SaveChanges();

        return notebook.Id;
    }

    private static async Task<List<string>> PublicSlugsAsync(HttpClient client, string? search = null)
    {
        var url = "/api/notebooks/public?pageSize=100";
        if (search is not null)
        {
            url += $"&search={Uri.EscapeDataString(search)}";
        }

        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = await ReadAsync(response);

        return body.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("slug").GetString()!)
            .ToList();
    }

    private static async Task<string> IssueAsync(HttpClient client, Guid notebookId, Guid ownerId)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"/api/notebooks/{notebookId}/access-code", ownerId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = await ReadAsync(response);

        return body.RootElement.GetProperty("code").GetString()!;
    }

    private static async Task<VerifyResult> VerifyAsync(HttpClient client, string userName, string slug, string code)
    {
        using var response = await PostCodeAsync(client, userName, slug, code);

        return response.IsSuccessStatusCode
            ? new VerifyResult(null, response.StatusCode)
            : new VerifyResult(await CodeAsync(response), response.StatusCode);
    }

    private static Task<HttpResponseMessage> PostCodeAsync(HttpClient client, string userName, string slug, string code)
        => SendAsync(client, HttpMethod.Post, $"/api/notebooks/by-url/{userName}/{slug}/access-code", null, $$"""{"code":"{{code}}"}""");

    private static Task<HttpResponseMessage> GetByUrlAsync(HttpClient client, string userName, string slug, string? code)
        => client.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/notebooks/by-url/{userName}/{slug}")
        {
            Headers = { { "X-Notebook-Code", code ?? string.Empty } },
        });

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, Guid? asUser, string? json = null)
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

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var body = await ReadAsync(response);

        return body.RootElement.GetProperty("code").GetString();
    }

    private static string Token(Guid userId)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey));

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "SharpNote",
            Audience = "SharpNote",
            Subject = new ClaimsIdentity([new Claim("sub", userId.ToString())]),
            IssuedAt = DateTime.UtcNow.AddMinutes(-1),
            Expires = DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });
    }

    private sealed record VerifyResult(string? Error, HttpStatusCode Status);
}
