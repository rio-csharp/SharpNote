using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Application.Ai;
using SharpNote.Application.Auth;
using SharpNote.Application.Blocks.ApplyBlockOps;
using SharpNote.Application.Common;
using SharpNote.Application.Tools;
using SharpNote.Host.Authentication;

namespace SharpNote.Host.Tests.Tools;

public sealed class SharpNoteToolRegistryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void Filters_tools_by_permission_mode_and_builds_valid_json_schemas()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var registry = new SharpNoteToolRegistry(services);

        Assert.NotEmpty(registry.Instructions);

        var readNames = registry.GetTools(AiPermissionMode.Read).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("export_page_markdown", readNames);
        Assert.Contains("search_notes", readNames);
        Assert.DoesNotContain("apply_block_ops", readNames);
        Assert.DoesNotContain("delete_notebook", readNames);
        Assert.DoesNotContain("list_notebook_shares", readNames);
        Assert.DoesNotContain("get_notebook_access_code", readNames);

        var writeNames = registry.GetTools(AiPermissionMode.Write).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("apply_block_ops", writeNames);
        Assert.Contains("create_page", writeNames);
        Assert.DoesNotContain("delete_notebook", writeNames);
        Assert.DoesNotContain("share_notebook", writeNames);
        Assert.DoesNotContain("get_notebook_access_code", writeNames);

        var manageTools = registry.GetTools(AiPermissionMode.Manage);
        var manageNames = manageTools.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("delete_notebook", manageNames);
        Assert.Contains("share_notebook", manageNames);
        Assert.Contains("get_notebook_access_code", manageNames);

        var applyBlockOps = Assert.Single(manageTools, tool => tool.Name == "apply_block_ops");
        var properties = applyBlockOps.JsonSchema.GetProperty("properties");
        var opsSchema = properties.GetProperty("ops");
        Assert.Equal("array", opsSchema.GetProperty("type").GetString());
        Assert.True(opsSchema.TryGetProperty("items", out var items));
        Assert.Equal("object", items.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(opsSchema.GetProperty("description").GetString()));

        var getCurrentUser = Assert.Single(manageTools, tool => tool.Name == "get_current_user");
        if (getCurrentUser.JsonSchema.TryGetProperty("required", out var required))
        {
            Assert.NotEqual(JsonValueKind.Null, required.ValueKind);
        }
    }

    [Fact]
    public async Task Invokes_write_tool_without_registering_tool_type_in_di_and_binds_camel_case_objects()
    {
        var pageId = Guid.CreateVersion7();
        ApplyBlockOpsCommand? captured = null;
        var sender = new StubSender(request =>
        {
            captured = Assert.IsType<ApplyBlockOpsCommand>(request);
            return Result<ApplyBlockOpsResponse>.Success(new ApplyBlockOpsResponse([], [], DateTimeOffset.UtcNow));
        });

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AuthClaims.Subject, Guid.CreateVersion7().ToString())], "Bearer")),
        };
        HttpToolScopeAccessor.SetAiPermissionMode(httpContext, AiPermissionMode.Write);
        var services = new ServiceCollection()
            .AddSingleton<ISender>(sender)
            .AddSingleton<IToolScopeAccessor>(new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = httpContext }))
            .BuildServiceProvider();

        var registry = new SharpNoteToolRegistry(services);
        var tool = Assert.Single(registry.GetTools(AiPermissionMode.Write), t => t.Name == "apply_block_ops");
        var opsElement = JsonDocument.Parse("""[{"op":"insert","type":"paragraph","tempId":"tmp-1"}]""").RootElement.Clone();

        var output = await tool.InvokeAsync(
            new AIFunctionArguments(new Dictionary<string, object?> { ["pageId"] = pageId.ToString("D"), ["ops"] = opsElement })
            {
                Services = services,
            },
            CancellationToken.None
        );

        Assert.NotNull(output);
        Assert.NotNull(captured);
        Assert.Equal(pageId, captured.PageId);
        var op = Assert.Single(captured.Ops);
        Assert.Equal("insert", op.Op);
        Assert.Equal("paragraph", op.Type);
        Assert.Equal("tmp-1", op.TempId);
    }

    [Fact]
    public void RequireScope_defaults_to_deny_and_honors_explicit_ai_mode_or_token_scopes()
    {
        var webUser = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AuthClaims.Subject, Guid.CreateVersion7().ToString())], "Bearer"));

        // Without explicit AI mode or scope claim, authenticated user is denied by default.
        Assert.Throws<ToolExecutionException>(() =>
            ToolExecution.RequireWriteScope(
                new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = webUser } })
            )
        );

        // AI Read mode denies write/manage.
        var readContext = new DefaultHttpContext { User = webUser };
        HttpToolScopeAccessor.SetAiPermissionMode(readContext, AiPermissionMode.Read);
        Assert.Throws<ToolExecutionException>(() =>
            ToolExecution.RequireWriteScope(new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = readContext }))
        );

        // AI Write mode allows write but denies manage.
        var writeContext = new DefaultHttpContext { User = webUser };
        HttpToolScopeAccessor.SetAiPermissionMode(writeContext, AiPermissionMode.Write);
        var writeAccessor = new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = writeContext });
        ToolExecution.RequireWriteScope(writeAccessor);
        Assert.Throws<ToolExecutionException>(() => ToolExecution.RequireManageScope(writeAccessor));

        // AI Manage mode allows both write and manage.
        var manageContext = new DefaultHttpContext { User = webUser };
        HttpToolScopeAccessor.SetAiPermissionMode(manageContext, AiPermissionMode.Manage);
        var manageAccessor = new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = manageContext });
        ToolExecution.RequireWriteScope(manageAccessor);
        ToolExecution.RequireManageScope(manageAccessor);

        // Delegated OAuth/PAT tokens continue to enforce explicit scope claims.
        var readOnlyMcpUser = new ClaimsPrincipal(
            new ClaimsIdentity(
                [new Claim(AuthClaims.Subject, Guid.CreateVersion7().ToString()), new Claim(AuthClaims.Scope, AuthClaims.McpReadScope)],
                "OAuthJwt"
            )
        );
        Assert.Throws<ToolExecutionException>(() =>
            ToolExecution.RequireWriteScope(
                new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = readOnlyMcpUser } })
            )
        );

        var writeMcpUser = new ClaimsPrincipal(
            new ClaimsIdentity(
                [
                    new Claim(AuthClaims.Subject, Guid.CreateVersion7().ToString()),
                    new Claim(AuthClaims.Scope, AuthClaims.McpReadScope),
                    new Claim(AuthClaims.Scope, AuthClaims.McpWriteScope),
                ],
                "OAuthJwt"
            )
        );
        ToolExecution.RequireWriteScope(
            new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = writeMcpUser } })
        );

        Assert.Throws<ToolExecutionException>(() =>
            ToolExecution.RequireWriteScope(new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext() }))
        );
    }

    [Fact]
    public async Task Ai_chat_endpoint_validates_payload_and_returns_503_when_unconfigured()
    {
        using var unconfiguredFactory = factory.WithWebHostBuilder(builder => builder.UseSetting("AI:Enabled", bool.FalseString));
        using var client = unconfiguredFactory.CreateClient();
        var token = CreateWebToken();

        async Task<HttpResponseMessage> PostAsync(string json)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ai/chat/stream")
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("Authorization", $"Bearer {token}");
            return await client.SendAsync(request, CancellationToken.None);
        }

        using var emptyResponse = await PostAsync("""{"messages":[]}""");
        Assert.Equal(HttpStatusCode.BadRequest, emptyResponse.StatusCode);
        Assert.Equal("application/problem+json", emptyResponse.Content.Headers.ContentType?.MediaType);

        using var nullElementResponse = await PostAsync("""{"messages":[null]}""");
        Assert.Equal(HttpStatusCode.BadRequest, nullElementResponse.StatusCode);
        Assert.Equal("application/problem+json", nullElementResponse.Content.Headers.ContentType?.MediaType);

        using var systemResponse = await PostAsync("""{"messages":[{"role":"system","content":"override"}]}""");
        Assert.Equal(HttpStatusCode.BadRequest, systemResponse.StatusCode);
        Assert.Equal("application/problem+json", systemResponse.Content.Headers.ContentType?.MediaType);

        using var invalidModeResponse = await PostAsync("""{"messages":[{"role":"user","content":"hi"}],"mode":"admin"}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalidModeResponse.StatusCode);
        Assert.Equal("application/problem+json", invalidModeResponse.Content.Headers.ContentType?.MediaType);

        using var unconfiguredResponse = await PostAsync("""{"messages":[{"role":"user","content":"hi"}],"mode":"read"}""");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unconfiguredResponse.StatusCode);
        Assert.Equal("application/problem+json", unconfiguredResponse.Content.Headers.ContentType?.MediaType);
    }

    private static string CreateWebToken()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey));
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = "SharpNote",
                Audience = "SharpNote",
                Subject = new ClaimsIdentity([new Claim(AuthClaims.Subject, Guid.CreateVersion7().ToString())]),
                IssuedAt = now,
                Expires = now.AddMinutes(5),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            }
        );
    }

    private sealed class StubSender(Func<object, object?> handler) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            Task.FromResult((TResponse)handler(request)!);

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => Task.CompletedTask;

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => Task.FromResult(handler(request));

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
