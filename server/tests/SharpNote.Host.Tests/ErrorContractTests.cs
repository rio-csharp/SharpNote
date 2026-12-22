using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string SigningKey = "integration-test-signing-key-long-enough-to-pass";

    public const string AccessCodeEncryptionKey = "qxyCpllCGjdGSsXYl79eq3cDUMTIraYgJe0IkF9xGwk=";

    public const string MediaUploadTicketKey = "c2hhcnBub3RlLWRldi11cGxvYWQtdGlja2V0LWtleSE=";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("AccessCodeEncryption:Key", AccessCodeEncryptionKey);
        builder.UseSetting("AccessCodeEncryption:KeyId", "default");
        builder.UseSetting("MediaUploadTicket:Key", MediaUploadTicketKey);
        builder.UseSetting(
            "ConnectionStrings:SharpNote",
            "Host=localhost;Port=5432;Database=sharpnote_tests;Username=sharpnote;Password=sharpnote_dev_password"
        );
        // The default environment is Development, whose appsettings file enables registration.
        // Tests must not depend on that, so the value is pinned to the appsettings.json default.
        builder.UseSetting("Auth:RegistrationEnabled", bool.FalseString);
        builder.UseSetting("OAuth:PublicBaseUrl", "https://note.example.com");
        builder.UseSetting("OAuth:WebBaseUrl", "https://note.example.com");
        builder.UseSetting("Media:Endpoint", "https://test.r2.cloudflarestorage.com");
        builder.UseSetting("Media:Bucket", "test-bucket");
        builder.UseSetting("Media:AccessKeyId", "test-ak");
        builder.UseSetting("Media:SecretAccessKey", "test-sk");
    }
}

public class ErrorContractTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private readonly IServiceProvider _services = factory.Services;

    [Fact]
    public async Task Unknown_route_is_a_problem_details_response()
    {
        using var response = await _client.GetAsync("/nope");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", await CodeAsync(response));
    }

    [Fact]
    public async Task Wrong_method_is_a_problem_details_response()
    {
        using var response = await _client.GetAsync("/api/auth/login");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal("method_not_allowed", await CodeAsync(response));
        Assert.Contains("POST", response.Content.Headers.Allow);
    }

    [Fact]
    public async Task Unsupported_media_type_is_a_problem_details_response()
    {
        using var content = new StringContent("not json", Encoding.UTF8, "text/plain");
        using var response = await _client.PostAsync("/api/auth/login", content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_missing_token_is_challenged_with_security_headers()
    {
        using var response = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("missing_token", await CodeAsync(response));
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Contains("nosniff", response.Headers.GetValues("X-Content-Type-Options"));
        Assert.Contains("no-referrer", response.Headers.GetValues("Referrer-Policy"));
    }

    [Fact]
    public async Task An_unparsable_token_is_rejected_as_invalid()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Add("Authorization", "Bearer not-a-token");
        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_token", await CodeAsync(response));
    }

    [Fact]
    public async Task An_expired_token_is_rejected_as_expired()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Add("Authorization", $"Bearer {ExpiredToken()}");
        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("token_expired", await CodeAsync(response));
    }

    [Fact]
    public async Task A_rejected_subject_still_carries_a_challenge()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Add("Authorization", $"Bearer {Token("not-a-guid", DateTime.UtcNow.AddMinutes(5))}");
        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_token", await CodeAsync(response));
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Registration_is_forbidden_when_the_deployment_disables_it()
    {
        using var content = new StringContent(
            """{"email":"tom@example.com","userName":"tom","password":"Passw0rd!","displayName":"Tom"}""",
            Encoding.UTF8,
            "application/json"
        );

        using var response = await _client.PostAsync("/api/auth/register", content);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("registration_disabled", await CodeAsync(response));
    }

    [Fact]
    public async Task An_invalid_body_is_a_validation_problem()
    {
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync("/api/auth/login", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_error", await CodeAsync(response));
    }

    [Fact]
    public async Task Malformed_json_does_not_leak_internal_serializer_details()
    {
        using var content = new StringContent("{not-json", Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync("/api/auth/login", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var detail = document.RootElement.GetProperty("detail").GetString() ?? string.Empty;
        Assert.DoesNotContain("System.", detail);
        Assert.DoesNotContain("Path:", detail);
    }

    [Fact]
    public async Task A_concurrency_conflict_that_reaches_the_handler_is_a_server_error()
    {
        // No feature lets one escape, so reaching this handler means a handler forgot to translate it.
        var context = new DefaultHttpContext { RequestServices = _services };
        context.Response.Body = new MemoryStream();

        var handled = await CreateHandler()
            .TryHandleAsync(context, new ConcurrencyConflictException(new InvalidOperationException()), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("unexpected_error", await ContextCodeAsync(context));
    }

    private GlobalExceptionHandler CreateHandler() =>
        new(_services.GetRequiredService<IProblemResponseWriter>(), NullLogger<GlobalExceptionHandler>.Instance);

    private static async Task<string?> ContextCodeAsync(HttpContext context)
    {
        Assert.Equal("application/problem+json", context.Response.ContentType);

        context.Response.Body.Position = 0;
        using var document = JsonDocument.Parse(await new StreamReader(context.Response.Body).ReadToEndAsync());
        var problem = document.RootElement;

        Assert.Equal(context.Response.StatusCode, problem.GetProperty("status").GetInt32());

        return problem.GetProperty("code").GetString();
    }

    private static string ExpiredToken() => Token(Guid.CreateVersion7().ToString(), DateTime.UtcNow.AddHours(-1));

    private static string Token(string subject, DateTime expires)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey));

        return new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = "SharpNote",
                Audience = "SharpNote",
                Subject = new ClaimsIdentity([new Claim("sub", subject)]),
                IssuedAt = expires.AddHours(-1),
                Expires = expires,
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            }
        );
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var problem = document.RootElement;

        Assert.Equal((int)response.StatusCode, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));

        return problem.GetProperty("code").GetString();
    }
}
