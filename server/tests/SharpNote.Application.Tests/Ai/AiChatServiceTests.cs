using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using SharpNote.Application.Ai;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Domain.Ai;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Ai;

public sealed class AiChatServiceTests
{
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid NotebookId = Guid.CreateVersion7();

    [Fact]
    public async Task Preserves_immutable_system_prompt_and_emits_context_deltas_only_on_change()
    {
        var page1 = Guid.CreateVersion7();
        var page2 = Guid.CreateVersion7();
        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [new ChatResponseUpdate(ChatRole.Assistant, "Reply 1")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Reply 2")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Reply 3")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Use Markdown tools.", []), repo);

        Guid? sessionId = null;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "First question", page1, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
        }
        Assert.NotNull(sessionId);

        // Same page, same mode -> no context preamble on second user message.
        await foreach (
            var _ in service.StreamMessageAsync(NotebookId, sessionId, "Follow up", page1, AiPermissionMode.Read, CancellationToken.None)
        ) { }

        // Switch page AND mode -> delta preamble emitted on third user message.
        await foreach (
            var _ in service.StreamMessageAsync(NotebookId, sessionId, "Now edit", page2, AiPermissionMode.Write, CancellationToken.None)
        ) { }

        Assert.Equal(3, client.RecordedRequests.Count);

        // System prompt is identical across all 3 turns and never contains page IDs.
        var sys0 = client.RecordedRequests[0][0].Text;
        var sys1 = client.RecordedRequests[1][0].Text;
        var sys2 = client.RecordedRequests[2][0].Text;
        Assert.Equal(sys0, sys1);
        Assert.Equal(sys1, sys2);
        Assert.DoesNotContain(page1.ToString("D"), sys0);
        Assert.DoesNotContain(page2.ToString("D"), sys0);

        // Turn 1 user message includes initial context.
        var turn1User = client.RecordedRequests[0][1].Text;
        Assert.Contains("active permission mode is 'read'", turn1User);
        Assert.Contains(page1.ToString("D"), turn1User);

        // Turn 2 user message has NO context update; prefix matches turn 1 byte-for-byte.
        Assert.Equal(turn1User, client.RecordedRequests[1][1].Text);
        Assert.Equal("Follow up", client.RecordedRequests[1][3].Text);

        // Turn 3 user message has context update for both mode and page; earlier prefix unchanged.
        Assert.Equal(turn1User, client.RecordedRequests[2][1].Text);
        Assert.Equal("Follow up", client.RecordedRequests[2][3].Text);
        var turn3User = client.RecordedRequests[2][5].Text;
        Assert.Contains("user switched permission mode to 'write'", turn3User);
        Assert.Contains($"user switched to viewing page '{page2:D}'", turn3User);
    }

    [Fact]
    public async Task Auto_compacts_into_new_session_and_marks_old_session_read_only()
    {
        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate(ChatRole.Assistant, "First answer"),
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new UsageContent(new UsageDetails { InputTokenCount = 500 })],
                },
            ],
            // Compaction summary turn:
            [new ChatResponseUpdate(ChatRole.Assistant, "Compacted summary of turn 1.")],
            // New session answer turn:
            [new ChatResponseUpdate(ChatRole.Assistant, "Second answer in new session.")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", []), repo, compactThresholdTokens: 400);

        Guid oldSessionId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Start", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                oldSessionId = GetGuidProperty(item.Data, "sessionId");
        }

        Guid newSessionId = Guid.Empty;
        var events = new List<AiStreamEvent>();
        await foreach (
            var item in service.StreamMessageAsync(
                NotebookId,
                oldSessionId,
                "Continue",
                null,
                AiPermissionMode.Read,
                CancellationToken.None
            )
        )
        {
            events.Add(item);
            if (item.Type == "session.compacted")
                newSessionId = GetGuidProperty(item.Data, "sessionId");
        }

        Assert.Contains(events, e => e.Type == "session.compacting");
        Assert.Contains(events, e => e.Type == "session.compacted");
        Assert.NotEqual(Guid.Empty, newSessionId);
        Assert.NotEqual(oldSessionId, newSessionId);

        var oldSession = await repo.FindByIdAsync(oldSessionId, CancellationToken.None);
        Assert.True(oldSession!.IsCompacted);

        var newSession = await repo.FindByIdAsync(newSessionId, CancellationToken.None);
        Assert.Equal(oldSessionId, newSession!.CompactedFromSessionId);

        var newMessages = await repo.ListMessagesAsync(newSessionId, CancellationToken.None);
        Assert.Equal(AiMessageKinds.Compaction, newMessages[0].Kind);
        Assert.Equal("Compacted summary of turn 1.", newMessages[0].Content);

        // Sending to the compacted old session is rejected.
        await Assert.ThrowsAsync<AiChatException>(async () =>
        {
            await foreach (
                var _ in service.StreamMessageAsync(
                    NotebookId,
                    oldSessionId,
                    "Should fail",
                    null,
                    AiPermissionMode.Read,
                    CancellationToken.None
                )
            ) { }
        });
    }

    [Fact]
    public async Task Does_not_chain_compact_a_freshly_compacted_session_even_with_low_threshold()
    {
        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [new ChatResponseUpdate(ChatRole.Assistant, "First")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Summary")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Reply in new session")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", []), repo, compactThresholdTokens: 1);

        Guid oldId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Hello", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                oldId = GetGuidProperty(item.Data, "sessionId");
        }

        var compacted = await service.CompactSessionAsync(NotebookId, oldId, CancellationToken.None);
        Assert.True(compacted.IsSuccess);
        var newSessionId = compacted.Value!.Id;
        Assert.Equal(0, compacted.Value.LastInputTokens);

        var events = new List<AiStreamEvent>();
        await foreach (
            var item in service.StreamMessageAsync(
                NotebookId,
                newSessionId,
                "Next question",
                null,
                AiPermissionMode.Read,
                CancellationToken.None
            )
        )
        {
            events.Add(item);
        }

        Assert.DoesNotContain(events, e => e.Type == "session.compacted");
        Assert.Contains(events, e => e.Type == "run.completed");
    }

    [Fact]
    public async Task GetSessionAsync_omits_empty_tool_call_assistant_rows()
    {
        var repo = new InMemoryAiSessionRepository();
        var echoTool = AIFunctionFactory.Create(() => "tool-result", "echo");
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new FunctionCallContent("call-1", "echo", new Dictionary<string, object?>())],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Final answer")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [echoTool]), repo);

        Guid sessionId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Run tool", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
        }

        var detail = await service.GetSessionAsync(sessionId, CancellationToken.None);
        Assert.True(detail.IsSuccess);
        Assert.Equal(2, detail.Value!.Messages.Count);
        Assert.Equal("user", detail.Value.Messages[0].Role);
        Assert.Equal("assistant", detail.Value.Messages[1].Role);
        Assert.Equal("Final answer", detail.Value.Messages[1].Content);
    }

    [Fact]
    public async Task Blocks_tool_above_active_permission_mode_and_returns_error_to_model()
    {
        var invoked = false;
        var writeTool = AIFunctionFactory.Create(
            () =>
            {
                invoked = true;
                return "written";
            },
            "create_page"
        );

        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new FunctionCallContent("call-1", "create_page", new Dictionary<string, object?>())],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Please switch to write mode.")],
        ]);
        var service = CreateService(
            client,
            new FakeToolProvider("Instructions", [writeTool], allowed: (_, m) => m >= AiPermissionMode.Write),
            repo
        );

        await foreach (
            var _ in service.StreamMessageAsync(NotebookId, null, "Create a page", null, AiPermissionMode.Read, CancellationToken.None)
        ) { }

        Assert.False(invoked);
        var toolMessage = Assert.Single(client.RecordedRequests[1], m => m.Role == ChatRole.Tool);
        var resultContent = Assert.Single(toolMessage.Contents.OfType<FunctionResultContent>());
        using var resultJson = JsonDocument.Parse(resultContent.Result?.ToString() ?? "{}");
        Assert.Contains("insufficient_scope", resultJson.RootElement.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Caps_tool_executions_per_turn()
    {
        var invoked = 0;
        var echoTool = AIFunctionFactory.Create(
            () =>
            {
                invoked++;
                return "ok";
            },
            "echo"
        );

        var calls = Enumerable
            .Range(0, AiChatService.MaxToolCallsPerTurn + 2)
            .Select(i => (AIContent)new FunctionCallContent($"call-{i}", "echo", new Dictionary<string, object?>()))
            .ToList();

        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = calls }],
            [new ChatResponseUpdate(ChatRole.Assistant, "Finished.")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [echoTool]), repo);

        await foreach (
            var _ in service.StreamMessageAsync(NotebookId, null, "Run many", null, AiPermissionMode.Read, CancellationToken.None)
        ) { }

        Assert.Equal(AiChatService.MaxToolCallsPerTurn, invoked);
    }

    private static AiChatService CreateService(
        IChatClient client,
        IAiToolProvider tools,
        IAiSessionRepository repository,
        int compactThresholdTokens = 64_000
    )
    {
        var clientFactory = new FakeClientFactory(client);
        var options = new AiOptions
        {
            Enabled = true,
            ApiKey = "sk-test",
            Model = "test-model",
            MaxToolIterations = 4,
            CompactThresholdTokens = compactThresholdTokens,
        };
        var unitOfWork = new NoOpUnitOfWork();
        var toolInvoker = new AiToolInvoker(tools, NullLogger<AiToolInvoker>.Instance);
        var compactor = new AiSessionCompactor(tools, clientFactory, options, repository, unitOfWork, TimeProvider.System);

        return new(
            tools,
            clientFactory,
            options,
            repository,
            unitOfWork,
            new StubCurrentUserAccessor(UserId),
            new StubNotebookAccessResolver(),
            TimeProvider.System,
            toolInvoker,
            compactor
        );
    }

    private static Guid GetGuidProperty(object? data, string name)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(data));
        return doc.RootElement.GetProperty(name).GetGuid();
    }

    private sealed class StubCurrentUserAccessor(Guid userId) : ICurrentUserAccessor
    {
        public Guid? UserId => userId;
    }

    private sealed class NoOpUnitOfWork : IUnitOfWork
    {
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void DiscardChanges() { }

        public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class StubNotebookAccessResolver : INotebookAccessResolver
    {
        private static Result<NotebookGrant> Ok(Guid notebookId)
        {
            var user = User.Create("rio", "rio@example.com", "Rio", "hash", DateTimeOffset.UtcNow);
            var notebook = Notebook.Create(user.Id, "Test", null, "test", DateTimeOffset.UtcNow);
            return Result.Success(new NotebookGrant(user, notebook, user.UserName, user.DisplayName, NotebookRole.Manage));
        }

        public Task<Result<NotebookGrant>> RequireReadAsync(Guid notebookId, CancellationToken cancellationToken) =>
            Task.FromResult(Ok(notebookId));

        public Task<Result<NotebookGrant>> RequireWriteAsync(
            Guid notebookId,
            CancellationToken cancellationToken,
            bool lockForUpdate = false
        ) => Task.FromResult(Ok(notebookId));

        public Task<Result<NotebookGrant>> RequireManageAsync(
            Guid notebookId,
            CancellationToken cancellationToken,
            bool lockForUpdate = false
        ) => Task.FromResult(Ok(notebookId));

        public Task<Result<NotebookGrant>> RequireOwnerAsync(
            Guid notebookId,
            CancellationToken cancellationToken,
            bool lockForUpdate = false
        ) => Task.FromResult(Ok(notebookId));
    }

    private sealed class InMemoryAiSessionRepository : IAiSessionRepository
    {
        private readonly Dictionary<Guid, AiSession> _sessions = [];
        private readonly List<AiMessage> _messages = [];

        public Task<AiSession?> FindByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult(_sessions.GetValueOrDefault(sessionId));

        public Task<IReadOnlyList<AiSession>> ListByNotebookAsync(Guid userId, Guid notebookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AiSession>>(
                _sessions
                    .Values.Where(s => s.UserId == userId && s.NotebookId == notebookId)
                    .OrderByDescending(s => s.UpdatedAtUtc)
                    .ToArray()
            );

        public Task<IReadOnlyList<AiMessage>> ListMessagesAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AiMessage>>(_messages.Where(m => m.SessionId == sessionId).OrderBy(m => m.Sequence).ToArray());

        public void AddSession(AiSession session) => _sessions[session.Id] = session;

        public void AddMessage(AiMessage message) => _messages.Add(message);
    }

    private sealed class FakeToolProvider(
        string instructions,
        IReadOnlyList<AIFunction> tools,
        Func<string, AiPermissionMode, bool>? allowed = null
    ) : IAiToolProvider
    {
        public string Instructions => instructions;
        public IReadOnlyList<AIFunction> AllTools => tools;

        public bool IsToolAllowed(string toolName, AiPermissionMode mode) => allowed?.Invoke(toolName, mode) ?? true;
    }

    private sealed class FakeClientFactory(IChatClient client) : IAiChatClientFactory
    {
        public IChatClient Create(string model) => client;
    }

    private sealed class FakeChatClient(IReadOnlyList<IReadOnlyList<ChatResponseUpdate>> turns) : IChatClient
    {
        private int _turnIndex;
        public List<IReadOnlyList<ChatMessage>> RecordedRequests { get; } = [];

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
            RecordedRequests.Add(messages.ToList());
            var updates = turns[_turnIndex++];
            foreach (var update in updates)
            {
                yield return update;
                await Task.Yield();
            }
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
