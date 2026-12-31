using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SharpNote.Application.Ai;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Ai;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Ai;

public sealed class AiChatServiceTests
{
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid NotebookId = Guid.CreateVersion7();

    [Fact]
    public async Task Running_session_rejects_competing_writes_but_remains_readable()
    {
        var session = AiSession.Create(UserId, NotebookId, "Running", DateTimeOffset.UtcNow);
        var repo = new InMemoryAiSessionRepository { BusySessionId = session.Id };
        repo.AddSession(session);
        var service = CreateService(new FakeChatClient([]), new FakeToolProvider("Tools", []), repo);

        Assert.Equal("ai_session_busy", (await service.PrepareStreamAsync(NotebookId, session.Id)).Error?.Code);
        Assert.Equal("ai_session_busy", (await service.CompactSessionAsync(NotebookId, session.Id)).Error?.Code);
        Assert.Equal("ai_session_busy", (await service.RenameSessionAsync(session.Id, "New name")).Error?.Code);
        Assert.Equal("ai_session_busy", (await service.DeleteSessionAsync(session.Id)).Error?.Code);
        Assert.True((await service.GetSessionAsync(session.Id)).IsSuccess);
        Assert.Equal(0, repo.SaveCount);
    }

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
        Assert.Contains($"notebook '{NotebookId:D}'", turn1User);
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
    public async Task Compaction_preserves_full_tool_list_with_tool_mode_none()
    {
        var repo = new InMemoryAiSessionRepository();
        var echoTool = AIFunctionFactory.Create(() => "ok", "echo");
        var client = new FakeChatClient([
            [new ChatResponseUpdate(ChatRole.Assistant, "First")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Summary")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [echoTool]), repo);

        Guid sessionId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Hello", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
        }

        var compacted = await service.CompactSessionAsync(NotebookId, sessionId, CancellationToken.None);
        Assert.True(compacted.IsSuccess);

        Assert.Equal(2, client.RecordedOptions.Count);
        var compactOptions = client.RecordedOptions[1];
        Assert.NotNull(compactOptions);
        Assert.Single(compactOptions.Tools!);
        Assert.Equal("echo", compactOptions.Tools![0].Name);
        Assert.Equal(ChatToolMode.None, compactOptions.ToolMode);
    }

    [Fact]
    public async Task Persists_assistant_and_each_tool_result_immediately_before_subsequent_tool_failure()
    {
        var repo = new InMemoryAiSessionRepository();
        var firstTool = AIFunctionFactory.Create(() => "mutated-note", "first_tool");
        var failingTool = AIFunctionFactory.Create(
            (Func<string>)(() => throw new OperationCanceledException("stream canceled")),
            "second_tool"
        );
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents =
                    [
                        new FunctionCallContent("call-1", "first_tool", new Dictionary<string, object?>()),
                        new FunctionCallContent("call-2", "second_tool", new Dictionary<string, object?>()),
                    ],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Done")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [firstTool, failingTool]), repo);

        Guid sessionId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Do two things", null, AiPermissionMode.Write, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
        }

        var messages = await repo.ListMessagesAsync(sessionId, CancellationToken.None);
        Assert.Contains(messages, m => m.Role == "assistant" && m.ToolCallsJson is not null);
        Assert.Contains(messages, m => m.Role == "tool" && m.ToolName == "first_tool" && m.Content.Contains("mutated-note"));
        Assert.True(repo.SaveCount >= 5);
    }

    [Fact]
    public async Task Persists_tool_result_before_yielding_tool_finished_even_when_sse_consumer_stops_immediately()
    {
        var repo = new InMemoryAiSessionRepository();
        var executions = 0;
        var writeTool = AIFunctionFactory.Create(
            () =>
            {
                executions++;
                return """{"pageId":"p-1","created":true}""";
            },
            "create_page"
        );
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new FunctionCallContent("call-write", "create_page", new Dictionary<string, object?>())],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Should not be requested")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [writeTool]), repo);

        Guid sessionId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Create a page", null, AiPermissionMode.Write, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
            if (item.Type == "tool.finished")
                break;
        }

        Assert.Equal(1, executions);
        Assert.Single(client.RecordedRequests);
        var messages = await repo.ListMessagesAsync(sessionId, CancellationToken.None);
        Assert.Contains(messages, m => m.Role == "assistant" && m.ToolCallsJson is not null);
        Assert.Contains(messages, m =>
            m.Role == "tool" && m.ToolCallId == "call-write" && m.ToolName == "create_page" && m.Content.Contains("p-1")
        );
    }

    [Fact]
    public async Task Cancelling_midway_through_multiple_tools_persists_completed_tool_and_recovers_session_without_reexecuting_writes()
    {
        var repo = new InMemoryAiSessionRepository();
        var firstRuns = 0;
        var secondRuns = 0;
        var firstTool = AIFunctionFactory.Create(
            () =>
            {
                firstRuns++;
                return """{"status":"written-1"}""";
            },
            "write_first"
        );
        var secondTool = AIFunctionFactory.Create(
            (CancellationToken ct) =>
            {
                ct.ThrowIfCancellationRequested();
                secondRuns++;
                return """{"status":"written-2"}""";
            },
            "write_second"
        );

        var client = new FakeChatClient([
            [
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents =
                    [
                        new FunctionCallContent("call-1", "write_first", new Dictionary<string, object?>()),
                        new FunctionCallContent("call-2", "write_second", new Dictionary<string, object?>()),
                    ],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Recovered safely without re-running writes.")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [firstTool, secondTool]), repo);

        using var cts = new CancellationTokenSource();
        Guid sessionId = Guid.Empty;

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (
                var item in service.StreamMessageAsync(NotebookId, null, "Run two write tools", null, AiPermissionMode.Write, cts.Token)
            )
            {
                if (item.Type == "session.ready")
                    sessionId = GetGuidProperty(item.Data, "sessionId");
                if (item.Type == "tool.finished")
                    cts.Cancel();
            }
        });

        Assert.Equal(1, firstRuns);
        Assert.Equal(0, secondRuns);

        var messagesAfterCancel = await repo.ListMessagesAsync(sessionId, CancellationToken.None);
        Assert.Contains(messagesAfterCancel, m => m.Role == "tool" && m.ToolCallId == "call-1" && m.Content.Contains("written-1"));
        Assert.DoesNotContain(messagesAfterCancel, m => m.Role == "tool" && m.ToolCallId == "call-2");

        var resumedEvents = new List<AiStreamEvent>();
        await foreach (
            var item in service.StreamMessageAsync(
                NotebookId,
                sessionId,
                "Continue after disconnect",
                null,
                AiPermissionMode.Write,
                CancellationToken.None
            )
        )
        {
            resumedEvents.Add(item);
        }

        Assert.Equal(1, firstRuns);
        Assert.Equal(0, secondRuns);
        Assert.Contains(resumedEvents, e => e.Type == "run.completed");

        var resumedRequest = client.RecordedRequests[1];
        var toolResults = resumedRequest
            .Where(m => m.Role == ChatRole.Tool)
            .SelectMany(m => m.Contents.OfType<FunctionResultContent>())
            .ToList();
        Assert.Contains(toolResults, r => r.CallId == "call-1" && (r.Result?.ToString() ?? "").Contains("written-1"));
        Assert.Contains(toolResults, r =>
            r.CallId == "call-2" && (r.Result?.ToString() ?? "").Contains("Tool execution did not record a result.")
        );
    }

    [Fact]
    public async Task Reaching_max_tool_iterations_completes_gracefully_with_continuation_notice()
    {
        var repo = new InMemoryAiSessionRepository();
        var echoTool = AIFunctionFactory.Create(() => "loop-ok", "echo");
        var turns = Enumerable
            .Range(0, 4)
            .Select(_ =>
                (IReadOnlyList<ChatResponseUpdate>)
                    [
                        new ChatResponseUpdate
                        {
                            Role = ChatRole.Assistant,
                            Contents = [new FunctionCallContent($"call-{Guid.NewGuid():N}", "echo", new Dictionary<string, object?>())],
                        },
                    ]
            )
            .ToList();
        var client = new FakeChatClient(turns);
        var service = CreateService(client, new FakeToolProvider("Instructions", [echoTool]), repo);

        var events = new List<AiStreamEvent>();
        Guid sessionId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Loop forever", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            events.Add(item);
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
        }

        Assert.DoesNotContain(events, e => e.Type == "run.failed");
        Assert.DoesNotContain(events, e => e.Type == "text.delta");
        var completed = Assert.Single(events, e => e.Type == "run.completed");
        using var completedJson = JsonDocument.Parse(JsonSerializer.Serialize(completed.Data));
        Assert.True(completedJson.RootElement.GetProperty("limitReached").GetBoolean());

        var detail = await service.GetSessionAsync(sessionId, CancellationToken.None);
        Assert.True(detail.IsSuccess);
        Assert.NotEqual(Guid.Empty, detail.Value!.Id);
    }

    [Fact]
    public async Task Rename_and_delete_session_validate_and_preserve_continuation_session()
    {
        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [new ChatResponseUpdate(ChatRole.Assistant, "First")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Summary")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", []), repo);

        Guid oldId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Hello", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                oldId = GetGuidProperty(item.Data, "sessionId");
        }

        var emptyRename = await service.RenameSessionAsync(oldId, "   ", CancellationToken.None);
        Assert.False(emptyRename.IsSuccess);
        Assert.Equal("ai_session_title_invalid", emptyRename.Error!.Code);

        var renamed = await service.RenameSessionAsync(oldId, "  Renamed chat  ", CancellationToken.None);
        Assert.True(renamed.IsSuccess);
        Assert.Equal("Renamed chat", renamed.Value!.Title);

        var compacted = await service.CompactSessionAsync(NotebookId, oldId, CancellationToken.None);
        Assert.True(compacted.IsSuccess);
        var newId = compacted.Value!.Id;
        Assert.Equal(oldId, compacted.Value.CompactedFromSessionId);

        var deleted = await service.DeleteSessionAsync(oldId, CancellationToken.None);
        Assert.True(deleted.IsSuccess);
        Assert.Null(await repo.FindByIdAsync(oldId, CancellationToken.None));

        var continuation = await repo.FindByIdAsync(newId, CancellationToken.None);
        Assert.NotNull(continuation);
        Assert.Null(continuation!.CompactedFromSessionId);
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

    [Fact]
    public async Task Executes_each_tool_invocation_in_an_isolated_disposed_service_scope()
    {
        var seenProviders = new List<IServiceProvider?>();
        var disposedCount = 0;
        var scopeFactory = new TrackingServiceScopeFactory(() => disposedCount++);

        var probeTool = AIFunctionFactory.Create(
            (AIFunctionArguments args) =>
            {
                seenProviders.Add(args.Services);
                return "ok";
            },
            "probe"
        );

        var invoker = new AiToolInvoker(
            new FakeToolProvider("Instructions", [probeTool]),
            scopeFactory,
            NullLogger<AiToolInvoker>.Instance
        );
        var toolsByName = new Dictionary<string, AIFunction> { ["probe"] = probeTool };

        var first = await invoker.ExecuteAsync(toolsByName, "probe", null, AiPermissionMode.Read, CancellationToken.None);
        var second = await invoker.ExecuteAsync(toolsByName, "probe", null, AiPermissionMode.Read, CancellationToken.None);

        Assert.False(first.IsError);
        Assert.False(second.IsError);
        Assert.Equal(2, seenProviders.Count);
        Assert.NotNull(seenProviders[0]);
        Assert.NotNull(seenProviders[1]);
        Assert.NotSame(seenProviders[0], seenProviders[1]);
        Assert.Equal(2, disposedCount);
    }

    [Fact]
    public async Task Chat_and_compaction_forward_max_output_tokens_only_when_positive()
    {
        var configuredClient = new FakeChatClient([
            [new ChatResponseUpdate(ChatRole.Assistant, "Hello")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Summary")],
        ]);
        var configuredRepo = new InMemoryAiSessionRepository();
        var configuredService = CreateService(configuredClient, new FakeToolProvider("sys", []), configuredRepo, maxOutputTokens: 16_384);

        var sessionId = Guid.Empty;
        await foreach (var evt in configuredService.StreamMessageAsync(NotebookId, null, "Hi"))
        {
            if (evt.Type == "session.ready")
                sessionId = GetGuidProperty(evt.Data, "sessionId");
        }
        var compactResult = await configuredService.CompactSessionAsync(NotebookId, sessionId);

        Assert.True(compactResult.IsSuccess);
        Assert.Equal(2, configuredClient.RecordedOptions.Count);
        Assert.Equal(16_384, configuredClient.RecordedOptions[0]?.MaxOutputTokens);
        Assert.Equal(16_384, configuredClient.RecordedOptions[1]?.MaxOutputTokens);

        var unsetClient = new FakeChatClient([
            [new ChatResponseUpdate(ChatRole.Assistant, "Hello")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Summary")],
        ]);
        var unsetRepo = new InMemoryAiSessionRepository();
        var unsetService = CreateService(unsetClient, new FakeToolProvider("sys", []), unsetRepo, maxOutputTokens: 0);

        var unsetSessionId = Guid.Empty;
        await foreach (var evt in unsetService.StreamMessageAsync(NotebookId, null, "Hi"))
        {
            if (evt.Type == "session.ready")
                unsetSessionId = GetGuidProperty(evt.Data, "sessionId");
        }
        var unsetCompactResult = await unsetService.CompactSessionAsync(NotebookId, unsetSessionId);

        Assert.True(unsetCompactResult.IsSuccess);
        Assert.Equal(2, unsetClient.RecordedOptions.Count);
        Assert.Null(unsetClient.RecordedOptions[0]?.MaxOutputTokens);
        Assert.Null(unsetClient.RecordedOptions[1]?.MaxOutputTokens);
    }

    [Fact]
    public async Task Coalesces_persists_streams_and_replays_reasoning_across_tool_loop_and_subsequent_turns()
    {
        var repo = new InMemoryAiSessionRepository();
        var echoTool = AIFunctionFactory.Create(() => "tool-ok", "echo");
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = [new TextReasoningContent("Step 1: ")] },
                new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = [new TextReasoningContent("call tool.")] },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new TextReasoningContent("") { ProtectedData = "sig-turn1-a" }],
                },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new FunctionCallContent("call-1", "echo", new Dictionary<string, object?>())],
                },
            ],
            [
                new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = [new TextReasoningContent("Step 2: ")] },
                new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = [new TextReasoningContent("answer.")] },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new TextReasoningContent("") { ProtectedData = "sig-turn1-b" }],
                },
                new ChatResponseUpdate(ChatRole.Assistant, "Final answer"),
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Follow-up answer")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [echoTool]), repo);

        Guid sessionId = Guid.Empty;
        var reasoningDeltas = new List<string>();
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "First question", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
            else if (item.Type == "reasoning.delta")
            {
                using var doc = JsonDocument.Parse(JsonSerializer.Serialize(item.Data));
                reasoningDeltas.Add(doc.RootElement.GetProperty("text").GetString()!);
            }
        }

        Assert.Equal(["Step 1: ", "call tool.", "Step 2: ", "answer."], reasoningDeltas);

        var inLoopAssistant = Assert.Single(client.RecordedRequests[1], m => m.Role == ChatRole.Assistant);
        var inLoopReasoning = Assert.Single(inLoopAssistant.Contents.OfType<TextReasoningContent>());
        Assert.Equal("Step 1: call tool.", inLoopReasoning.Text);
        Assert.Equal("sig-turn1-a", inLoopReasoning.ProtectedData);

        await foreach (
            var _ in service.StreamMessageAsync(
                NotebookId,
                sessionId,
                "Second question",
                null,
                AiPermissionMode.Read,
                CancellationToken.None
            )
        ) { }

        var replayedAssistants = client.RecordedRequests[2].Where(m => m.Role == ChatRole.Assistant).ToList();
        Assert.Equal(2, replayedAssistants.Count);

        var replayedFirst = Assert.Single(replayedAssistants[0].Contents.OfType<TextReasoningContent>());
        Assert.Equal("Step 1: call tool.", replayedFirst.Text);
        Assert.Equal("sig-turn1-a", replayedFirst.ProtectedData);

        var replayedSecond = Assert.Single(replayedAssistants[1].Contents.OfType<TextReasoningContent>());
        Assert.Equal("Step 2: answer.", replayedSecond.Text);
        Assert.Equal("sig-turn1-b", replayedSecond.ProtectedData);

        var detail = await service.GetSessionAsync(sessionId, CancellationToken.None);
        Assert.True(detail.IsSuccess);
        var assistantResponses = detail.Value!.Messages.Where(m => m.Role == "assistant").ToList();
        Assert.Equal(3, assistantResponses.Count);
        Assert.Equal("Step 1: call tool.", assistantResponses[0].ReasoningContent);
        Assert.Equal("", assistantResponses[0].Content);
        Assert.Equal("Step 2: answer.", assistantResponses[1].ReasoningContent);
        Assert.Equal("Final answer", assistantResponses[1].Content);
        Assert.Null(assistantResponses[2].ReasoningContent);
        Assert.Equal("Follow-up answer", assistantResponses[2].Content);
    }

    [Fact]
    public async Task Preserves_reasoning_item_ids_and_multiple_reasoning_items_across_tool_loop_and_history_replay()
    {
        var repo = new InMemoryAiSessionRepository();
        var echoTool = AIFunctionFactory.Create(() => "tool-ok", "echo");
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents =
                    [
                        new TextReasoningContent("Thought A")
                        {
                            ProtectedData = "enc-a",
                            AdditionalProperties = new AdditionalPropertiesDictionary { ["reasoningItemId"] = "rs_001" },
                        },
                        new TextReasoningContent("Thought B")
                        {
                            ProtectedData = "enc-b",
                            AdditionalProperties = new AdditionalPropertiesDictionary { ["reasoningItemId"] = "rs_002" },
                        },
                        new FunctionCallContent("call-1", "echo", new Dictionary<string, object?>()),
                    ],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Done")],
            [new ChatResponseUpdate(ChatRole.Assistant, "Follow-up")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [echoTool]), repo);

        Guid sessionId = Guid.Empty;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Start", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
        }

        var inLoopAssistant = Assert.Single(client.RecordedRequests[1], m => m.Role == ChatRole.Assistant);
        var inLoopReasonings = inLoopAssistant.Contents.OfType<TextReasoningContent>().ToList();
        Assert.Equal(2, inLoopReasonings.Count);
        Assert.Equal("Thought A", inLoopReasonings[0].Text);
        Assert.Equal("enc-a", inLoopReasonings[0].ProtectedData);
        Assert.Equal("rs_001", inLoopReasonings[0].AdditionalProperties?["reasoningItemId"]);
        Assert.Equal("Thought B", inLoopReasonings[1].Text);
        Assert.Equal("enc-b", inLoopReasonings[1].ProtectedData);
        Assert.Equal("rs_002", inLoopReasonings[1].AdditionalProperties?["reasoningItemId"]);

        await foreach (
            var _ in service.StreamMessageAsync(NotebookId, sessionId, "Next", null, AiPermissionMode.Read, CancellationToken.None)
        ) { }

        var replayedAssistant = client.RecordedRequests[2].First(m => m.Role == ChatRole.Assistant);
        var replayedReasonings = replayedAssistant.Contents.OfType<TextReasoningContent>().ToList();
        Assert.Equal(2, replayedReasonings.Count);
        Assert.Equal("Thought A", replayedReasonings[0].Text);
        Assert.Equal("enc-a", replayedReasonings[0].ProtectedData);
        Assert.Equal("rs_001", replayedReasonings[0].AdditionalProperties?["reasoningItemId"]);
        Assert.Equal("Thought B", replayedReasonings[1].Text);
        Assert.Equal("enc-b", replayedReasonings[1].ProtectedData);
        Assert.Equal("rs_002", replayedReasonings[1].AdditionalProperties?["reasoningItemId"]);

        var tokensWithReasoning = AiMessageMapper.EstimateTokens([
            new ChatMessage(ChatRole.Assistant, [new TextReasoningContent(new string('x', 300)), new TextContent("ok")]),
        ]);
        var tokensWithoutReasoning = AiMessageMapper.EstimateTokens([new ChatMessage(ChatRole.Assistant, [new TextContent("ok")])]);
        Assert.True(tokensWithReasoning > tokensWithoutReasoning + 90);
    }

    [Fact]
    public async Task Splits_reasoning_item_when_previous_block_has_protected_data_without_item_id_and_next_block_has_item_id()
    {
        var repo = new InMemoryAiSessionRepository();
        var echoTool = AIFunctionFactory.Create(() => "tool-ok", "echo");
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = [new TextReasoningContent("Block 1")] },
                new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = [new TextReasoningContent("") { ProtectedData = "sig-1" }] },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents =
                    [
                        new TextReasoningContent("Block 2")
                        {
                            AdditionalProperties = new AdditionalPropertiesDictionary { ["reasoningItemId"] = "rs_002" },
                        },
                    ],
                },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents =
                    [
                        new TextReasoningContent("")
                        {
                            ProtectedData = "sig-2",
                            AdditionalProperties = new AdditionalPropertiesDictionary { ["reasoningItemId"] = "rs_002" },
                        },
                    ],
                },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new FunctionCallContent("call-1", "echo", new Dictionary<string, object?>())],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Done")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [echoTool]), repo);

        await foreach (var _ in service.StreamMessageAsync(NotebookId, null, "Start", null, AiPermissionMode.Read, CancellationToken.None))
        { }

        var inLoopAssistant = Assert.Single(client.RecordedRequests[1], m => m.Role == ChatRole.Assistant);
        var reasonings = inLoopAssistant.Contents.OfType<TextReasoningContent>().ToList();
        Assert.Equal(2, reasonings.Count);
        Assert.Equal("Block 1", reasonings[0].Text);
        Assert.Equal("sig-1", reasonings[0].ProtectedData);
        Assert.Null(reasonings[0].AdditionalProperties);
        Assert.Equal("Block 2", reasonings[1].Text);
        Assert.Equal("sig-2", reasonings[1].ProtectedData);
        Assert.Equal("rs_002", reasonings[1].AdditionalProperties?["reasoningItemId"]);
    }

    [Fact]
    public async Task Merges_split_streaming_function_call_chunks_sharing_call_id()
    {
        var receivedQuery = "";
        var receivedLimit = 0;
        var searchTool = AIFunctionFactory.Create(
            (string query, int limit) =>
            {
                receivedQuery = query;
                receivedLimit = limit;
                return "found";
            },
            "search_notes"
        );

        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = [new FunctionCallContent("call-1", "search_notes", null)] },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new FunctionCallContent("call-1", "", new Dictionary<string, object?> { ["query"] = "architecture" })],
                },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new FunctionCallContent("call-1", "", new Dictionary<string, object?> { ["limit"] = 5 })],
                },
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents = [new FunctionCallContent("call-1", "", new Dictionary<string, object?>())],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "Done")],
        ]);
        var service = CreateService(client, new FakeToolProvider("Instructions", [searchTool]), repo);

        await foreach (var _ in service.StreamMessageAsync(NotebookId, null, "Search", null, AiPermissionMode.Read, CancellationToken.None))
        { }

        Assert.Equal("architecture", receivedQuery);
        Assert.Equal(5, receivedLimit);
    }

    [Fact]
    public async Task Skips_replaying_protected_reasoning_data_when_model_or_endpoint_changes()
    {
        var repo = new InMemoryAiSessionRepository();
        var turn1Client = new FakeChatClient([
            [
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents =
                    [
                        new TextReasoningContent("Secret thought")
                        {
                            ProtectedData = "provider-a-sig",
                            AdditionalProperties = new AdditionalPropertiesDictionary { ["reasoningItemId"] = "rs_a" },
                        },
                    ],
                },
                new ChatResponseUpdate(ChatRole.Assistant, "First answer"),
            ],
        ]);
        var serviceModelA = CreateService(
            turn1Client,
            new FakeToolProvider("Instructions", []),
            repo,
            model: "model-a",
            baseUrl: "https://provider-a.example/v1"
        );

        Guid sessionId = Guid.Empty;
        await foreach (
            var item in serviceModelA.StreamMessageAsync(NotebookId, null, "Hi", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
                sessionId = GetGuidProperty(item.Data, "sessionId");
        }

        var switchedModelClient = new FakeChatClient([
            [new ChatResponseUpdate(ChatRole.Assistant, "Second answer")],
        ]);
        var serviceModelB = CreateService(
            switchedModelClient,
            new FakeToolProvider("Instructions", []),
            repo,
            model: "model-b",
            baseUrl: "https://provider-a.example/v1"
        );

        await foreach (
            var _ in serviceModelB.StreamMessageAsync(
                NotebookId,
                sessionId,
                "Follow up",
                null,
                AiPermissionMode.Read,
                CancellationToken.None
            )
        ) { }

        var replayedAfterModelSwitch = Assert.Single(switchedModelClient.RecordedRequests[0], m => m.Role == ChatRole.Assistant);
        Assert.Empty(replayedAfterModelSwitch.Contents.OfType<TextReasoningContent>());
        Assert.Equal("First answer", replayedAfterModelSwitch.Text);

        var switchedEndpointClient = new FakeChatClient([
            [new ChatResponseUpdate(ChatRole.Assistant, "Compacted summary")],
        ]);
        var serviceEndpointB = CreateService(
            switchedEndpointClient,
            new FakeToolProvider("Instructions", []),
            repo,
            model: "model-a",
            baseUrl: "https://provider-b.example/v1"
        );

        var compacted = await serviceEndpointB.CompactSessionAsync(NotebookId, sessionId, CancellationToken.None);
        Assert.True(compacted.IsSuccess);
        var replayedInCompact = switchedEndpointClient.RecordedRequests[0].First(m => m.Role == ChatRole.Assistant);
        Assert.Empty(replayedInCompact.Contents.OfType<TextReasoningContent>());

        var detail = await serviceModelB.GetSessionAsync(sessionId, CancellationToken.None);
        Assert.True(detail.IsSuccess);
        Assert.Equal("Secret thought", detail.Value!.Messages[1].ReasoningContent);
    }

    private static AiChatService CreateService(
        IChatClient client,
        IAiToolProvider tools,
        IAiSessionRepository repository,
        int compactThresholdTokens = 64_000,
        int maxOutputTokens = 0,
        string model = "test-model",
        string baseUrl = ""
    )
    {
        var clientFactory = new FakeClientFactory(client);
        var options = new AiOptions
        {
            Enabled = true,
            BaseUrl = baseUrl,
            ApiKey = "sk-test",
            Model = model,
            MaxToolIterations = 4,
            CompactThresholdTokens = compactThresholdTokens,
            MaxOutputTokens = maxOutputTokens,
        };
        var unitOfWork = new CountingUnitOfWork(repository as InMemoryAiSessionRepository);
        var toolInvoker = new AiToolInvoker(tools, new TrackingServiceScopeFactory(), NullLogger<AiToolInvoker>.Instance);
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

    private sealed class CountingUnitOfWork(InMemoryAiSessionRepository? repo) : IUnitOfWork
    {
        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            repo?.RecordSave();
            return Task.CompletedTask;
        }

        public void DiscardChanges() { }

        public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class StubNotebookAccessResolver : INotebookAccessResolver
    {
        private static Result<NotebookGrant> Ok(Guid notebookId)
        {
            var user = User.Create("rio", "rio@example.com", "Rio", "hash", DateTimeOffset.UtcNow);
            var notebook = Notebook.Create(user.Id, "Test", null, null, "test", DateTimeOffset.UtcNow);
            return Result.Success(new NotebookGrant(user, notebook, user.UserName, user.DisplayName, IsOwner: true));
        }

        public Task<Result<NotebookGrant>> RequireReadAsync(Guid notebookId, CancellationToken cancellationToken) =>
            Task.FromResult(Ok(notebookId));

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

        public int SaveCount { get; private set; }

        public Guid? BusySessionId { get; init; }

        public Task<bool> TryLockForRequestAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult(sessionId != BusySessionId);

        public void RecordSave() => SaveCount++;

        public Task<IReadOnlyList<Guid>> ListContinuationIdsAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(
                _sessions.Values.Where(s => s.CompactedFromSessionId == sessionId).Select(s => s.Id).ToArray()
            );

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

        public void RemoveSession(AiSession session)
        {
            _sessions.Remove(session.Id);
            _messages.RemoveAll(m => m.SessionId == session.Id);
            foreach (var key in _sessions.Keys.ToList())
            {
                var candidate = _sessions[key];
                if (candidate.CompactedFromSessionId == session.Id)
                {
                    typeof(AiSession).GetProperty(nameof(AiSession.CompactedFromSessionId))!.SetValue(candidate, null);
                }
            }
        }

        public void AddMessage(AiMessage message) => _messages.Add(message);
    }

    [Fact]
    public async Task Executes_consecutive_read_only_tools_in_parallel_preserving_order_and_keeps_writes_sequential()
    {
        var activeReads = 0;
        var maxConcurrentReads = 0;
        var writeObservedActiveReads = -1;
        var batchBarriers = new[]
        {
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        var batchEntered = new int[2];

        var readTool = AIFunctionFactory.Create(
            async (string id, int batch) =>
            {
                var current = Interlocked.Increment(ref activeReads);
                while (true)
                {
                    var snapshot = Volatile.Read(ref maxConcurrentReads);
                    if (current <= snapshot || Interlocked.CompareExchange(ref maxConcurrentReads, current, snapshot) == snapshot)
                        break;
                }

                if (Interlocked.Increment(ref batchEntered[batch]) >= 2)
                {
                    batchBarriers[batch].TrySetResult();
                }

                try
                {
                    await batchBarriers[batch].Task.WaitAsync(TimeSpan.FromSeconds(5));
                    return $"read:{id}";
                }
                finally
                {
                    Interlocked.Decrement(ref activeReads);
                }
            },
            "read_note"
        );

        var writeTool = AIFunctionFactory.Create(
            (string id) =>
            {
                writeObservedActiveReads = Volatile.Read(ref activeReads);
                return $"write:{id}";
            },
            "write_note"
        );

        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [
                new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents =
                    [
                        new FunctionCallContent("c1", "read_note", new Dictionary<string, object?> { ["id"] = "1", ["batch"] = 0 }),
                        new FunctionCallContent("c2", "read_note", new Dictionary<string, object?> { ["id"] = "2", ["batch"] = 0 }),
                        new FunctionCallContent("c3", "write_note", new Dictionary<string, object?> { ["id"] = "3" }),
                        new FunctionCallContent("c4", "read_note", new Dictionary<string, object?> { ["id"] = "4", ["batch"] = 1 }),
                        new FunctionCallContent("c5", "read_note", new Dictionary<string, object?> { ["id"] = "5", ["batch"] = 1 }),
                    ],
                },
            ],
            [new ChatResponseUpdate(ChatRole.Assistant, "All done")],
        ]);
        var provider = new FakeToolProvider("Use tools.", [readTool, writeTool], readOnly: name => name == "read_note");
        var service = CreateService(client, provider, repo);

        var finishedIds = new List<string>();
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Read and write", null, AiPermissionMode.Write, CancellationToken.None)
        )
        {
            if (item.Type == "tool.finished")
            {
                finishedIds.Add(JsonSerializer.SerializeToElement(item.Data).GetProperty("id").GetString()!);
            }
        }

        Assert.InRange(maxConcurrentReads, 2, AiChatService.MaxConcurrentReadOnlyToolCalls);
        Assert.Equal(0, writeObservedActiveReads);
        Assert.Equal(["c1", "c2", "c3", "c4", "c5"], finishedIds);
        Assert.Equal(2, batchEntered[0]);
        Assert.Equal(2, batchEntered[1]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Cancellation_during_parallel_reads_saves_only_completed_results_once(int completed)
    {
        using var cts = new CancellationTokenSource();
        var lastStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = AiChatService.MaxConcurrentReadOnlyToolCalls + completed;
        var readTool = AIFunctionFactory.Create(
            (int id, CancellationToken ct) =>
            {
                if (completed == 1 && id == 1)
                    return Task.FromResult("completed");
                // Each call beyond the worker limit requires a completed read.
                if (id == count - 1)
                    lastStarted.SetResult();
                return blocked.Task.WaitAsync(ct);
            },
            "read_note"
        );
        var calls = Enumerable
            .Range(0, count)
            .Select(i => (AIContent)new FunctionCallContent($"c{i}", "read_note", new Dictionary<string, object?> { ["id"] = i }))
            .ToArray();
        var client = new FakeChatClient([
            [new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = calls }],
        ]);
        var repo = new InMemoryAiSessionRepository();
        var service = CreateService(client, new FakeToolProvider("Use tools.", [readTool], readOnly: _ => true), repo);
        var sessionId = Guid.Empty;

        async Task StreamAsync()
        {
            await foreach (var item in service.StreamMessageAsync(NotebookId, null, "Read", null, AiPermissionMode.Read, cts.Token))
            {
                if (item.Type == "session.ready")
                    sessionId = GetGuidProperty(item.Data, "sessionId");
            }
        }

        var stream = StreamAsync();
        await lastStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var saves = repo.SaveCount;
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream);

        Assert.Equal(saves + (completed == 0 ? 0 : 1), repo.SaveCount);
        var messages = await repo.ListMessagesAsync(sessionId, CancellationToken.None);
        if (completed == 0)
        {
            Assert.DoesNotContain(messages, m => m.Role == "tool");
            return;
        }

        var result = Assert.Single(messages, m => m.Role == "tool");
        Assert.Equal("c1", result.ToolCallId);
        Assert.Contains("completed", result.Content);
    }

    [Fact]
    public async Task Parallel_read_only_batch_stops_at_max_tool_calls_per_turn_and_reports_overflow_error()
    {
        var executedCount = 0;
        var readTool = AIFunctionFactory.Create(
            (string id) =>
            {
                Interlocked.Increment(ref executedCount);
                return $"ok:{id}";
            },
            "read_note"
        );

        var totalCalls = AiChatService.MaxToolCallsPerTurn + 2;
        var calls = Enumerable
            .Range(0, totalCalls)
            .Select(i => (AIContent)new FunctionCallContent($"c{i}", "read_note", new Dictionary<string, object?> { ["id"] = $"{i}" }))
            .ToArray();

        var repo = new InMemoryAiSessionRepository();
        var client = new FakeChatClient([
            [new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = calls }],
            [new ChatResponseUpdate(ChatRole.Assistant, "Done")],
        ]);
        var provider = new FakeToolProvider("Use tools.", [readTool], readOnly: name => name == "read_note");
        var service = CreateService(client, provider, repo);

        var sessionId = Guid.Empty;
        var finishedCount = 0;
        await foreach (
            var item in service.StreamMessageAsync(NotebookId, null, "Read many", null, AiPermissionMode.Read, CancellationToken.None)
        )
        {
            if (item.Type == "session.ready")
            {
                sessionId = GetGuidProperty(item.Data, "sessionId");
            }
            else if (item.Type == "tool.finished")
            {
                finishedCount++;
            }
        }

        Assert.Equal(AiChatService.MaxToolCallsPerTurn, executedCount);
        Assert.Equal(AiChatService.MaxToolCallsPerTurn, finishedCount);

        var messages = await repo.ListMessagesAsync(sessionId, CancellationToken.None);
        var toolMessages = messages.Where(m => m.Role == "tool").ToArray();
        Assert.Equal(totalCalls, toolMessages.Length);
        Assert.Contains("Maximum of", toolMessages[AiChatService.MaxToolCallsPerTurn].Content);
        Assert.Contains("Maximum of", toolMessages[AiChatService.MaxToolCallsPerTurn + 1].Content);
    }

    private sealed class FakeToolProvider(
        string instructions,
        IReadOnlyList<AIFunction> tools,
        Func<string, AiPermissionMode, bool>? allowed = null,
        Func<string, bool>? readOnly = null
    ) : IAiToolProvider
    {
        public string Instructions => instructions;
        public IReadOnlyList<AIFunction> AllTools => tools;

        public bool IsToolAllowed(string toolName, AiPermissionMode mode) => allowed?.Invoke(toolName, mode) ?? true;

        public bool IsToolReadOnly(string toolName) => readOnly?.Invoke(toolName) ?? false;
    }

    private sealed class FakeClientFactory(IChatClient client) : IAiChatClientFactory
    {
        public IChatClient Create(string model) => client;
    }

    private sealed class FakeChatClient(IReadOnlyList<IReadOnlyList<ChatResponseUpdate>> turns) : IChatClient
    {
        private int _turnIndex;
        public List<IReadOnlyList<ChatMessage>> RecordedRequests { get; } = [];
        public List<ChatOptions?> RecordedOptions { get; } = [];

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
            RecordedOptions.Add(options);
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

    private sealed class TrackingServiceScopeFactory(Action? onDispose = null) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new TrackingScope(onDispose);

        private sealed class TrackingScope(Action? onDispose) : IServiceScope
        {
            public IServiceProvider ServiceProvider { get; } = new StubServiceProvider();

            public void Dispose() => onDispose?.Invoke();
        }

        private sealed class StubServiceProvider : IServiceProvider
        {
            public object? GetService(Type serviceType) => null;
        }
    }
}
