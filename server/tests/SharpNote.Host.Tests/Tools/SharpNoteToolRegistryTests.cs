using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Application.Ai;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Application.Auth;
using SharpNote.Application.Blocks.ApplyBlockOps;
using SharpNote.Application.Blocks.Native;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Tools;
using SharpNote.Domain.Ai;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Host.Authentication;

namespace SharpNote.Host.Tests.Tools;

public sealed class SharpNoteToolRegistryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void Exposes_full_tool_list_with_permission_annotations_and_enforces_mode_checks()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var registry = new SharpNoteToolRegistry(services);

        Assert.NotEmpty(registry.Instructions);
        Assert.DoesNotContain("sign_media_urls", registry.Instructions);
        Assert.Contains("notebookId", registry.Instructions);
        Assert.Contains("mode='append'", registry.Instructions);
        Assert.Contains("```mermaid", registry.Instructions);
        Assert.Contains("```tree", registry.Instructions);

        var allTools = registry.AllTools;
        var exportPage = Assert.Single(allTools, tool => tool.Name == "export_page_markdown");
        Assert.StartsWith("[Permission: read]", exportPage.Description);
        Assert.True(registry.IsToolAllowed("export_page_markdown", AiPermissionMode.Read));

        var getNativeSchema = Assert.Single(allTools, tool => tool.Name == "get_native_document_schema");
        Assert.StartsWith("[Permission: read]", getNativeSchema.Description);
        Assert.True(registry.IsToolAllowed("get_native_document_schema", AiPermissionMode.Read));

        var lookupPronunciation = Assert.Single(allTools, tool => tool.Name == "lookup_word_pronunciation");
        Assert.StartsWith("[Permission: read]", lookupPronunciation.Description);
        Assert.True(registry.IsToolAllowed("lookup_word_pronunciation", AiPermissionMode.Read));

        var lookupPronunciations = Assert.Single(allTools, tool => tool.Name == "lookup_word_pronunciations");
        Assert.StartsWith("[Permission: read]", lookupPronunciations.Description);
        Assert.True(registry.IsToolAllowed("lookup_word_pronunciations", AiPermissionMode.Read));
        Assert.Contains("lookup_word_pronunciations", registry.Instructions);
        var batchPronunciationProps = lookupPronunciations.JsonSchema.GetProperty("properties");
        Assert.Equal("array", batchPronunciationProps.GetProperty("words").GetProperty("type").GetString());
        Assert.True(batchPronunciationProps.TryGetProperty("includeDefinitions", out _));

        var schemaText = NativeDocument.DescribeSchema();
        Assert.Contains("Omit \"marks\"", schemaText);
        foreach (var blockType in BlockTypes.All)
        {
            Assert.Contains(blockType, schemaText);
        }
        Assert.Contains("use \"mermaid\" to render Mermaid diagrams", schemaText);
        Assert.Contains("use \"tree\" to render interactive directory trees", schemaText);

        var exportNative = Assert.Single(allTools, tool => tool.Name == "export_page_native");
        Assert.StartsWith("[Permission: read]", exportNative.Description);
        Assert.True(registry.IsToolAllowed("export_page_native", AiPermissionMode.Read));

        var importNative = Assert.Single(allTools, tool => tool.Name == "import_page_native");
        Assert.StartsWith("[Permission: write]", importNative.Description);
        Assert.False(registry.IsToolAllowed("import_page_native", AiPermissionMode.Read));
        Assert.True(registry.IsToolAllowed("import_page_native", AiPermissionMode.Write));

        var applyBlockOps = Assert.Single(allTools, tool => tool.Name == "apply_block_ops");
        Assert.StartsWith("[Permission: write]", applyBlockOps.Description);
        Assert.False(registry.IsToolAllowed("apply_block_ops", AiPermissionMode.Read));
        Assert.True(registry.IsToolAllowed("apply_block_ops", AiPermissionMode.Write));

        Assert.DoesNotContain(allTools, tool => tool.Name == "decline_notebook_invitation");
        Assert.DoesNotContain(allTools, tool => tool.Name == "accept_notebook_invitation");
        Assert.DoesNotContain(allTools, tool => tool.Name == "list_notebook_invitations");
        Assert.DoesNotContain(allTools, tool => tool.Name == "delete_notebook");
        Assert.DoesNotContain(allTools, tool => tool.Name == "update_page");
        Assert.DoesNotContain(allTools, tool => tool.Name == "delete_page");

        string[] expectedPageTools =
        [
            "get_notebook_page_tree",
            "get_page",
            "get_page_by_url",
            "list_trashed_pages",
            "create_page",
            "change_page_title",
            "change_page_icon",
            "change_page_slug",
            "move_page",
            "trash_page",
            "restore_page",
        ];
        foreach (var toolName in expectedPageTools)
        {
            Assert.Single(allTools, tool => tool.Name == toolName);
        }

        var createPageTool = Assert.Single(allTools, tool => tool.Name == "create_page");
        var createPageProps = createPageTool.JsonSchema.GetProperty("properties");
        Assert.False(createPageProps.TryGetProperty("kind", out _));
        Assert.True(createPageProps.TryGetProperty("icon", out _));

        var changePageTitle = Assert.Single(allTools, tool => tool.Name == "change_page_title");
        Assert.StartsWith("[Permission: write]", changePageTitle.Description);
        var changePageIcon = Assert.Single(allTools, tool => tool.Name == "change_page_icon");
        Assert.StartsWith("[Permission: write]", changePageIcon.Description);

        var trashPageTool = Assert.Single(allTools, tool => tool.Name == "trash_page");
        Assert.StartsWith("[Permission: write]", trashPageTool.Description);

        var createNotebook = Assert.Single(allTools, tool => tool.Name == "create_notebook");
        Assert.False(createNotebook.JsonSchema.GetProperty("properties").TryGetProperty("visibility", out _));

        var listNotebooks = Assert.Single(allTools, tool => tool.Name == "list_notebooks");
        Assert.False(listNotebooks.JsonSchema.GetProperty("properties").TryGetProperty("sort", out _));

        var setPin = Assert.Single(allTools, tool => tool.Name == "set_notebook_pin");
        Assert.StartsWith("[Permission: manage]", setPin.Description);

        var shareNotebook = Assert.Single(allTools, tool => tool.Name == "share_notebook");
        Assert.False(shareNotebook.JsonSchema.GetProperty("properties").TryGetProperty("role", out _));

        var leaveShared = Assert.Single(allTools, tool => tool.Name == "leave_shared_notebook");
        Assert.StartsWith("[Permission: write]", leaveShared.Description);
        Assert.False(registry.IsToolAllowed("leave_shared_notebook", AiPermissionMode.Read));
        Assert.True(registry.IsToolAllowed("leave_shared_notebook", AiPermissionMode.Write));

        Assert.False(registry.IsToolAllowed("get_notebook_access_code", AiPermissionMode.Write));
        Assert.True(registry.IsToolAllowed("get_notebook_access_code", AiPermissionMode.Manage));

        var getMediaQuota = Assert.Single(allTools, tool => tool.Name == "get_media_quota");
        Assert.StartsWith("[Permission: read]", getMediaQuota.Description);
        Assert.True(registry.IsToolAllowed("get_media_quota", AiPermissionMode.Read));

        Assert.DoesNotContain(allTools, tool => tool.Name == "sign_media_urls");

        var createMediaUploadTicket = Assert.Single(allTools, tool => tool.Name == "create_media_upload_ticket");
        Assert.StartsWith("[Permission: write]", createMediaUploadTicket.Description);
        Assert.Contains("reusable", createMediaUploadTicket.Description);
        Assert.Contains(".md", createMediaUploadTicket.Description);
        Assert.False(registry.IsToolAllowed("create_media_upload_ticket", AiPermissionMode.Read));
        Assert.True(registry.IsToolAllowed("create_media_upload_ticket", AiPermissionMode.Write));
        Assert.Contains(
            "notebookId",
            createMediaUploadTicket.JsonSchema.GetProperty("required").EnumerateArray().Select(e => e.GetString())
        );

        var deleteMedia = Assert.Single(allTools, tool => tool.Name == "delete_media");
        Assert.StartsWith("[Permission: write]", deleteMedia.Description);
        Assert.False(registry.IsToolAllowed("delete_media", AiPermissionMode.Read));
        Assert.True(registry.IsToolAllowed("delete_media", AiPermissionMode.Write));

        var properties = applyBlockOps.JsonSchema.GetProperty("properties");
        var opsSchema = properties.GetProperty("ops");
        Assert.Equal("array", opsSchema.GetProperty("type").GetString());
        Assert.True(opsSchema.TryGetProperty("items", out var items));
        Assert.Equal("object", items.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(opsSchema.GetProperty("description").GetString()));

        var getCurrentUser = Assert.Single(allTools, tool => tool.Name == "get_current_user");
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
            return Result.Success(new ApplyBlockOpsResponse([], DateTimeOffset.UtcNow));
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
        var tool = Assert.Single(registry.AllTools, t => t.Name == "apply_block_ops");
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

        Assert.Throws<ToolExecutionException>(() =>
            ToolExecution.RequireWriteScope(
                new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = webUser } })
            )
        );

        var readContext = new DefaultHttpContext { User = webUser };
        HttpToolScopeAccessor.SetAiPermissionMode(readContext, AiPermissionMode.Read);
        Assert.Throws<ToolExecutionException>(() =>
            ToolExecution.RequireWriteScope(new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = readContext }))
        );

        var writeContext = new DefaultHttpContext { User = webUser };
        HttpToolScopeAccessor.SetAiPermissionMode(writeContext, AiPermissionMode.Write);
        var writeAccessor = new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = writeContext });
        ToolExecution.RequireWriteScope(writeAccessor);
        Assert.Throws<ToolExecutionException>(() => ToolExecution.RequireManageScope(writeAccessor));

        var manageContext = new DefaultHttpContext { User = webUser };
        HttpToolScopeAccessor.SetAiPermissionMode(manageContext, AiPermissionMode.Manage);
        var manageAccessor = new HttpToolScopeAccessor(new HttpContextAccessor { HttpContext = manageContext });
        ToolExecution.RequireWriteScope(manageAccessor);
        ToolExecution.RequireManageScope(manageAccessor);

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
        var notebookId = Guid.CreateVersion7();

        async Task<HttpResponseMessage> PostAsync(string json)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ai/chat/stream")
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("Authorization", $"Bearer {token}");
            return await client.SendAsync(request, CancellationToken.None);
        }

        using var emptyContentResponse = await PostAsync($$"""{"notebookId":"{{notebookId}}","content":""}""");
        Assert.Equal(HttpStatusCode.BadRequest, emptyContentResponse.StatusCode);
        Assert.Equal("application/problem+json", emptyContentResponse.Content.Headers.ContentType?.MediaType);

        using var invalidModeResponse = await PostAsync($$"""{"notebookId":"{{notebookId}}","content":"hi","mode":"admin"}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalidModeResponse.StatusCode);
        Assert.Equal("application/problem+json", invalidModeResponse.Content.Headers.ContentType?.MediaType);

        using var unconfiguredResponse = await PostAsync($$"""{"notebookId":"{{notebookId}}","content":"hi","mode":"read"}""");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unconfiguredResponse.StatusCode);
        Assert.Equal("application/problem+json", unconfiguredResponse.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Ai_chat_sse_stream_serializes_compacted_message_as_camelCase_and_enforces_pre_stream_404_and_409()
    {
        var userId = Guid.CreateVersion7();
        var notebookId = Guid.CreateVersion7();
        var repo = new InMemorySessionRepo();
        var fakeClient = new FakeStreamChatClient([
            [
                new ChatResponseUpdate(ChatRole.Assistant, "First reply"),
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new UsageContent(new UsageDetails { InputTokenCount = 500 })],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Compacted summary text")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Second reply")],
        ]);

        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("AI:Enabled", bool.TrueString);
            builder.UseSetting("AI:ApiKey", "sk-test");
            builder.UseSetting("AI:Model", "test-model");
            builder.UseSetting("AI:CompactThresholdTokens", "100");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAiChatClientFactory>();
                services.AddSingleton<IAiChatClientFactory>(new FakeClientFactory(fakeClient));
                services.RemoveAll<IAiSessionRepository>();
                services.AddSingleton<IAiSessionRepository>(repo);
                services.RemoveAll<IUnitOfWork>();
                services.AddSingleton<IUnitOfWork>(new NoOpUow());
                services.RemoveAll<INotebookAccessResolver>();
                services.AddSingleton<INotebookAccessResolver>(new AlwaysAllowNotebookAccess());
            });
        });

        using var client = customFactory.CreateClient();
        var token = CreateWebToken(userId);

        async Task<HttpResponseMessage> PostAsync(string json)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ai/chat/stream")
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("Authorization", $"Bearer {token}");
            return await client.SendAsync(request, CancellationToken.None);
        }

        // Unknown session returns 404 before starting SSE.
        using var notFound = await PostAsync(
            $$"""{"notebookId":"{{notebookId}}","sessionId":"{{Guid.CreateVersion7()}}","content":"hi"}"""
        );
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        Assert.Equal("application/problem+json", notFound.Content.Headers.ContentType?.MediaType);

        // Turn 1 creates a session.
        using var turn1 = await PostAsync($$"""{"notebookId":"{{notebookId}}","content":"hello"}""");
        Assert.Equal(HttpStatusCode.OK, turn1.StatusCode);
        var turn1Body = await turn1.Content.ReadAsStringAsync(CancellationToken.None);
        var sessionId = ExtractSseData(turn1Body, "session.ready").GetProperty("sessionId").GetGuid();

        // Turn 2 triggers auto-compact and emits camelCase message.content.
        using var turn2 = await PostAsync($$"""{"notebookId":"{{notebookId}}","sessionId":"{{sessionId}}","content":"continue"}""");
        Assert.Equal(HttpStatusCode.OK, turn2.StatusCode);
        var turn2Body = await turn2.Content.ReadAsStringAsync(CancellationToken.None);
        var compactedData = ExtractSseData(turn2Body, "session.compacted");
        var messageEl = compactedData.GetProperty("message");
        Assert.Equal("Compacted summary text", messageEl.GetProperty("content").GetString());
        Assert.Equal("compaction", messageEl.GetProperty("kind").GetString());
        Assert.Equal("user", messageEl.GetProperty("role").GetString());

        // Sending to the old compacted session returns 409 before starting SSE.
        using var conflict = await PostAsync($$"""{"notebookId":"{{notebookId}}","sessionId":"{{sessionId}}","content":"again"}""");
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("application/problem+json", conflict.Content.Headers.ContentType?.MediaType);
    }

    private static JsonElement ExtractSseData(string sseBody, string eventName)
    {
        var blocks = sseBody.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        foreach (var block in blocks)
        {
            var lines = block.Split('\n');
            var typeLine = lines.FirstOrDefault(l => l.StartsWith("event: ", StringComparison.Ordinal));
            var dataLine = lines.FirstOrDefault(l => l.StartsWith("data: ", StringComparison.Ordinal));
            if (typeLine == $"event: {eventName}" && dataLine is not null)
            {
                return JsonDocument.Parse(dataLine[6..]).RootElement.Clone();
            }
        }
        throw new Xunit.Sdk.XunitException($"SSE event '{eventName}' not found in:\n{sseBody}");
    }

    private static string CreateWebToken(Guid? subject = null)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey));
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = "SharpNote",
                Audience = "SharpNote",
                Subject = new ClaimsIdentity([new Claim(AuthClaims.Subject, (subject ?? Guid.CreateVersion7()).ToString())]),
                IssuedAt = now,
                Expires = now.AddMinutes(5),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            }
        );
    }

    private sealed class FakeClientFactory(IChatClient client) : IAiChatClientFactory
    {
        public IChatClient Create(string model) => client;
    }

    private sealed class FakeStreamChatClient(IReadOnlyList<IReadOnlyList<ChatResponseUpdate>> turns) : IChatClient
    {
        private int _index;

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default
        )
        {
            foreach (var update in turns[_index++])
            {
                yield return update;
                await Task.Yield();
            }
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }

    private sealed class InMemorySessionRepo : IAiSessionRepository
    {
        private readonly Dictionary<Guid, AiSession> _sessions = [];
        private readonly List<AiMessage> _messages = [];

        public Task<bool> TryLockForRequestAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<Guid>> ListContinuationIdsAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(
                _sessions.Values.Where(s => s.CompactedFromSessionId == sessionId).Select(s => s.Id).ToArray()
            );

        public Task<AiSession?> FindByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult(_sessions.GetValueOrDefault(sessionId));

        public Task<IReadOnlyList<AiSession>> ListByNotebookAsync(Guid userId, Guid notebookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AiSession>>(
                _sessions.Values.Where(s => s.UserId == userId && s.NotebookId == notebookId).ToArray()
            );

        public Task<IReadOnlyList<AiMessage>> ListMessagesAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AiMessage>>(_messages.Where(m => m.SessionId == sessionId).OrderBy(m => m.Sequence).ToArray());

        public void AddSession(AiSession session) => _sessions[session.Id] = session;

        public void RemoveSession(AiSession session)
        {
            _sessions.Remove(session.Id);
            _messages.RemoveAll(m => m.SessionId == session.Id);
        }

        public void AddMessage(AiMessage message) => _messages.Add(message);
    }

    private sealed class NoOpUow : IUnitOfWork
    {
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void DiscardChanges() { }

        public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class AlwaysAllowNotebookAccess : INotebookAccessResolver
    {
        private static Result<NotebookGrant> Ok()
        {
            var user = User.Create("rio", "rio@example.com", "Rio", "hash", DateTimeOffset.UtcNow);
            var notebook = Notebook.Create(user.Id, "Notes", null, null, "notes", DateTimeOffset.UtcNow);
            return Result.Success(new NotebookGrant(user, notebook, user.UserName, user.DisplayName, IsOwner: true));
        }

        public Task<Result<NotebookGrant>> RequireReadAsync(Guid notebookId, CancellationToken cancellationToken) => Task.FromResult(Ok());

        public Task<Result<NotebookGrant>> RequireOwnerAsync(
            Guid notebookId,
            CancellationToken cancellationToken,
            bool lockForUpdate = false
        ) => Task.FromResult(Ok());
    }

    private sealed class StubSender(Func<object, object?> handler) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            Task.FromResult((TResponse)handler(request)!);
    }
}
