using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Ai;

namespace SharpNote.Application.Ai;

public sealed record AiStreamEvent(string Type, object? Data = null);

public sealed class AiChatException(string message) : Exception(message);

public sealed record PreparedAiStream(Guid UserId, Guid NotebookId, AiSession? Session, IReadOnlyList<AiMessage> ExistingMessages);

public interface IAiToolProvider
{
    string Instructions { get; }
    IReadOnlyList<AIFunction> AllTools { get; }
    bool IsToolAllowed(string toolName, AiPermissionMode mode);
}

public interface IAiChatClientFactory
{
    IChatClient Create(string model);
}

public sealed class AiChatService(
    IAiToolProvider tools,
    IAiChatClientFactory clientFactory,
    AiOptions options,
    IAiSessionRepository sessionRepository,
    IUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    INotebookAccessResolver notebookAccess,
    TimeProvider timeProvider,
    IServiceProvider services,
    ILogger<AiChatService> logger
)
{
    public const int MaxMessageLength = 16_000;
    public const int MaxToolCallsPerTurn = 8;
    public const int MaxToolResultLength = 64_000;

    private const string DefaultCompactPrompt =
        "Summarize this conversation into a concise, self-contained handoff for the next session. Preserve the user's goals, important notebook/page IDs, key facts and decisions, edits already made, and any remaining tasks. Write clearly in the user's language without meta-commentary.";

    private const string CompactionPreamble =
        "[Compacted context from the previous session. Use this summary as prior conversation memory.]";

    public bool IsConfigured => options.Enabled && !string.IsNullOrWhiteSpace(options.ApiKey) && !string.IsNullOrWhiteSpace(options.Model);

    public async Task<Result<IReadOnlyList<AiSessionSummaryResponse>>> ListSessionsAsync(
        Guid notebookId,
        CancellationToken cancellationToken = default
    )
    {
        if (currentUser.UserId is not { } userId)
            return Result.Failure<IReadOnlyList<AiSessionSummaryResponse>>(Error.Unauthorized("unauthorized", "Authentication required."));

        var access = await notebookAccess.RequireReadAsync(notebookId, cancellationToken);
        if (access.Error is not null)
            return Result.Failure<IReadOnlyList<AiSessionSummaryResponse>>(access.Error);

        var items = await sessionRepository.ListByNotebookAsync(userId, notebookId, cancellationToken);
        return Result.Success<IReadOnlyList<AiSessionSummaryResponse>>(items.Select(ToSummary).ToArray());
    }

    public async Task<Result<AiSessionDetailResponse>> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not { } userId)
            return Result.Failure<AiSessionDetailResponse>(Error.Unauthorized("unauthorized", "Authentication required."));

        var session = await sessionRepository.FindByIdAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != userId)
            return Result.Failure<AiSessionDetailResponse>(Error.NotFound("ai_session_not_found", "AI session was not found."));

        var access = await notebookAccess.RequireReadAsync(session.NotebookId, cancellationToken);
        if (access.Error is not null)
            return Result.Failure<AiSessionDetailResponse>(access.Error);

        var messages = await sessionRepository.ListMessagesAsync(session.Id, cancellationToken);
        return Result.Success(ToDetail(session, messages));
    }

    public async Task<Result<AiSessionDetailResponse>> CompactSessionAsync(
        Guid notebookId,
        Guid sessionId,
        CancellationToken cancellationToken = default
    )
    {
        if (!IsConfigured)
            return Result.Failure<AiSessionDetailResponse>(Error.Unexpected("ai_not_configured", "AI is not configured."));

        if (currentUser.UserId is not { } userId)
            return Result.Failure<AiSessionDetailResponse>(Error.Unauthorized("unauthorized", "Authentication required."));

        var access = await notebookAccess.RequireReadAsync(notebookId, cancellationToken);
        if (access.Error is not null)
            return Result.Failure<AiSessionDetailResponse>(access.Error);

        var session = await sessionRepository.FindByIdAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != userId || session.NotebookId != notebookId)
            return Result.Failure<AiSessionDetailResponse>(Error.NotFound("ai_session_not_found", "AI session was not found."));

        if (session.IsCompacted)
            return Result.Failure<AiSessionDetailResponse>(
                Error.Conflict("ai_session_compacted", "This session has already been compacted.")
            );

        var existingMessages = await sessionRepository.ListMessagesAsync(session.Id, cancellationToken);
        if (existingMessages.Count == 0)
            return Result.Failure<AiSessionDetailResponse>(Error.Validation("ai_session_empty", "Cannot compact an empty session."));

        try
        {
            var (newSession, compactionMessage) = await PerformCompactAsync(session, existingMessages, cancellationToken);
            return Result.Success(ToDetail(newSession, [compactionMessage]));
        }
        catch (Exception ex) when (ex is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            return Result.Failure<AiSessionDetailResponse>(
                Error.Conflict("ai_session_conflict", "This session was modified concurrently. Please try again.")
            );
        }
    }

    public async Task<Result<PreparedAiStream>> PrepareStreamAsync(
        Guid notebookId,
        Guid? sessionId,
        CancellationToken cancellationToken = default
    )
    {
        if (currentUser.UserId is not { } userId)
            return Result.Failure<PreparedAiStream>(Error.Unauthorized("unauthorized", "Authentication required."));

        var access = await notebookAccess.RequireReadAsync(notebookId, cancellationToken);
        if (access.Error is not null)
            return Result.Failure<PreparedAiStream>(access.Error);

        if (sessionId is not { } existingId)
            return Result.Success(new PreparedAiStream(userId, notebookId, null, []));

        var found = await sessionRepository.FindByIdAsync(existingId, cancellationToken);
        if (found is null || found.UserId != userId || found.NotebookId != notebookId)
            return Result.Failure<PreparedAiStream>(Error.NotFound("ai_session_not_found", "AI session was not found."));

        if (found.IsCompacted)
            return Result.Failure<PreparedAiStream>(
                Error.Conflict(
                    "ai_session_compacted",
                    "This session has been compacted and is read-only. Please continue in the new session."
                )
            );

        var existingMessages = await sessionRepository.ListMessagesAsync(found.Id, cancellationToken);
        return Result.Success(new PreparedAiStream(userId, notebookId, found, existingMessages));
    }

    public async IAsyncEnumerable<AiStreamEvent> StreamMessageAsync(
        Guid notebookId,
        Guid? sessionId,
        string content,
        Guid? pageId = null,
        AiPermissionMode mode = AiPermissionMode.Read,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        if (!IsConfigured)
            throw new AiChatException("AI is not configured.");

        var prepared = await PrepareStreamAsync(notebookId, sessionId, cancellationToken);
        if (prepared.Error is not null)
            throw new AiChatException(prepared.Error.Message);

        await foreach (var item in StreamPreparedMessageAsync(prepared.Value!, content, pageId, mode, cancellationToken))
        {
            yield return item;
        }
    }

    public async IAsyncEnumerable<AiStreamEvent> StreamPreparedMessageAsync(
        PreparedAiStream prepared,
        string content,
        Guid? pageId = null,
        AiPermissionMode mode = AiPermissionMode.Read,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        if (!IsConfigured)
            throw new AiChatException("AI is not configured.");

        var now = timeProvider.GetUtcNow();
        AiSession session;
        IReadOnlyList<AiMessage> persistedMessages;

        if (prepared.Session is not null)
        {
            session = prepared.Session;
            persistedMessages = prepared.ExistingMessages;
        }
        else
        {
            session = AiSession.Create(prepared.UserId, prepared.NotebookId, content, now);
            sessionRepository.AddSession(session);
            await SaveOrThrowConflictAsync(cancellationToken);
            persistedMessages = [];
        }

        yield return new("session.ready", new { sessionId = session.Id, title = session.Title });

        if (
            options.CompactThresholdTokens > 0
            && persistedMessages.Any(m => m.Kind != AiMessageKinds.Compaction)
            && session.LastInputTokens >= options.CompactThresholdTokens
        )
        {
            var previousSessionId = session.Id;
            yield return new("session.compacting", new { sessionId = previousSessionId });
            var (newSession, compactionMessage) = await PerformCompactAsync(session, persistedMessages, cancellationToken);
            session = newSession;
            persistedMessages = [compactionMessage];
            yield return new(
                "session.compacted",
                new
                {
                    previousSessionId,
                    sessionId = session.Id,
                    title = session.Title,
                    message = ToMessageResponse(compactionMessage),
                }
            );
        }

        var modeName = AiPermissionModes.ToName(mode);
        var preamble = BuildContextPreamble(session, pageId, modeName);
        var nextSequence = persistedMessages.Count == 0 ? 1 : persistedMessages[^1].Sequence + 1;
        var userMessage = AiMessage.CreateUser(session.Id, nextSequence++, content, preamble, pageId, timeProvider.GetUtcNow());
        session.RecordContext(pageId, modeName, userMessage.CreatedAtUtc);
        sessionRepository.AddMessage(userMessage);
        await SaveOrThrowConflictAsync(cancellationToken);

        var history = new List<AiMessage>(persistedMessages.Count + 1);
        history.AddRange(persistedMessages);
        history.Add(userMessage);

        var chatMessages = BuildChatMessages(history);
        var client = clientFactory.Create(options.Model);
        var allTools = tools.AllTools;
        var toolsByName = allTools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
        var chatOptions = new ChatOptions { ModelId = options.Model, Tools = allTools.Cast<AITool>().ToList() };

        for (var turn = 0; turn < options.MaxToolIterations; turn++)
        {
            var calls = new Dictionary<string, FunctionCallContent>(StringComparer.Ordinal);
            var order = new List<string>();
            var text = new StringBuilder();
            long? observedInputTokens = null;

            await foreach (var update in client.GetStreamingResponseAsync(chatMessages, chatOptions, cancellationToken))
            {
                foreach (var error in update.Contents.OfType<ErrorContent>())
                    throw new AiChatException(error.Message ?? "The model returned an error.");

                foreach (var usage in update.Contents.OfType<UsageContent>())
                {
                    if (usage.Details.InputTokenCount is > 0)
                        observedInputTokens = usage.Details.InputTokenCount;
                }

                foreach (var textContent in update.Contents.OfType<TextContent>())
                {
                    if (string.IsNullOrEmpty(textContent.Text))
                        continue;
                    text.Append(textContent.Text);
                    yield return new("text.delta", new { text = textContent.Text });
                }

                foreach (var call in update.Contents.OfType<FunctionCallContent>())
                {
                    var id = string.IsNullOrWhiteSpace(call.CallId) ? $"call-{order.Count}" : call.CallId;
                    if (!calls.ContainsKey(id))
                        order.Add(id);
                    calls[id] = call;
                }
            }

            var assistantText = text.ToString();
            var assistantMessage = new ChatMessage(ChatRole.Assistant, assistantText);
            var storedCalls = new List<StoredToolCall>(order.Count);
            foreach (var id in order)
            {
                var call = calls[id];
                var callName = call.Name ?? "unknown";
                assistantMessage.Contents.Add(new FunctionCallContent(id, callName, call.Arguments));
                storedCalls.Add(
                    new StoredToolCall(id, callName, call.Arguments is { Count: > 0 } ? JsonSerializer.Serialize(call.Arguments) : "{}")
                );
            }
            chatMessages.Add(assistantMessage);

            var assistantRow = AiMessage.CreateAssistant(
                session.Id,
                nextSequence++,
                assistantText,
                storedCalls.Count > 0 ? JsonSerializer.Serialize(storedCalls) : null,
                timeProvider.GetUtcNow()
            );
            sessionRepository.AddMessage(assistantRow);

            var latestInputTokens = observedInputTokens is > 0
                ? (int)Math.Min(int.MaxValue, observedInputTokens.Value)
                : EstimateTokens(chatMessages);
            session.RecordTokenUsage(latestInputTokens, timeProvider.GetUtcNow());

            if (order.Count == 0)
            {
                await SaveOrThrowConflictAsync(cancellationToken);
                yield return new(
                    "run.completed",
                    new
                    {
                        sessionId = session.Id,
                        inputTokens = session.LastInputTokens,
                        compactThresholdTokens = options.CompactThresholdTokens,
                    }
                );
                yield break;
            }

            for (var index = 0; index < order.Count; index++)
            {
                var id = order[index];
                var call = calls[id];
                var toolName = call.Name ?? "";
                string result;
                bool isError;

                if (index >= MaxToolCallsPerTurn)
                {
                    result = JsonSerializer.Serialize(new { error = $"Maximum of {MaxToolCallsPerTurn} tool calls per turn exceeded." });
                    isError = true;
                }
                else
                {
                    var args = call.Arguments is { Count: > 0 } ? JsonSerializer.Serialize(call.Arguments) : "{}";
                    yield return new(
                        "tool.started",
                        new
                        {
                            id,
                            name = toolName,
                            arguments = args,
                        }
                    );

                    (result, isError) = await ExecuteToolAsync(toolsByName, toolName, call.Arguments, mode, cancellationToken);
                    yield return new(
                        "tool.finished",
                        new
                        {
                            id,
                            name = toolName,
                            isError,
                        }
                    );
                }

                chatMessages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(id, result)]));
                sessionRepository.AddMessage(
                    AiMessage.CreateTool(session.Id, nextSequence++, id, toolName, result, timeProvider.GetUtcNow())
                );
            }

            await SaveOrThrowConflictAsync(cancellationToken);
        }

        throw new AiChatException("AI tool-call limit exceeded.");
    }

    private async Task SaveOrThrowConflictAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            throw new AiChatException("This session is busy with another request. Please try again.");
        }
    }

    private async Task<(AiSession NewSession, AiMessage CompactionMessage)> PerformCompactAsync(
        AiSession oldSession,
        IReadOnlyList<AiMessage> oldMessages,
        CancellationToken cancellationToken
    )
    {
        var prompt = string.IsNullOrWhiteSpace(options.CompactPrompt) ? DefaultCompactPrompt : options.CompactPrompt.Trim();
        var compactMessages = BuildChatMessages(oldMessages);
        compactMessages.Add(new ChatMessage(ChatRole.User, prompt));

        var client = clientFactory.Create(options.Model);
        var summaryBuilder = new StringBuilder();
        await foreach (
            var update in client.GetStreamingResponseAsync(compactMessages, new ChatOptions { ModelId = options.Model }, cancellationToken)
        )
        {
            foreach (var error in update.Contents.OfType<ErrorContent>())
                throw new AiChatException(error.Message ?? "Failed to compact conversation.");
            foreach (var textContent in update.Contents.OfType<TextContent>())
            {
                if (!string.IsNullOrEmpty(textContent.Text))
                    summaryBuilder.Append(textContent.Text);
            }
        }

        var summary = summaryBuilder.ToString().Trim();
        if (string.IsNullOrEmpty(summary))
            throw new AiChatException("Compaction returned an empty summary.");

        var now = timeProvider.GetUtcNow();
        oldSession.MarkCompacted(now);

        var newSession = AiSession.Create(oldSession.UserId, oldSession.NotebookId, oldSession.Title, now, oldSession.Id);
        var compactionMessage = AiMessage.CreateCompaction(newSession.Id, 1, summary, CompactionPreamble, now);

        sessionRepository.AddSession(newSession);
        sessionRepository.AddMessage(compactionMessage);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return (newSession, compactionMessage);
    }

    private async Task<(string Result, bool IsError)> ExecuteToolAsync(
        IReadOnlyDictionary<string, AIFunction> toolsByName,
        string toolName,
        IDictionary<string, object?>? arguments,
        AiPermissionMode mode,
        CancellationToken cancellationToken
    )
    {
        if (!toolsByName.TryGetValue(toolName, out var function))
        {
            return (JsonSerializer.Serialize(new { error = $"Unknown SharpNote tool '{toolName}'." }), true);
        }

        if (!tools.IsToolAllowed(toolName, mode))
        {
            return (
                JsonSerializer.Serialize(
                    new { error = $"insufficient_scope: Tool '{toolName}' is not allowed in '{AiPermissionModes.ToName(mode)}' mode." }
                ),
                true
            );
        }

        try
        {
            var invocationArguments = arguments is null
                ? new AIFunctionArguments { Services = services }
                : new AIFunctionArguments(arguments) { Services = services };
            var invocationResult = await function.InvokeAsync(invocationArguments, cancellationToken);
            var text = invocationResult switch
            {
                null => "",
                string s => s,
                JsonElement element => element.ValueKind == JsonValueKind.String ? element.GetString() ?? "" : element.GetRawText(),
                _ => JsonSerializer.Serialize(invocationResult),
            };
            if (text.Length > MaxToolResultLength)
            {
                text = $"{text[..MaxToolResultLength]}\n...[truncated]";
            }
            return (text, false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var root = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
            logger.LogWarning(root, "AI tool '{ToolName}' execution failed.", toolName);
            return (JsonSerializer.Serialize(new { error = root.Message }), true);
        }
    }

    private List<ChatMessage> BuildChatMessages(IReadOnlyList<AiMessage> rows)
    {
        var list = new List<ChatMessage>(rows.Count + 1) { new(ChatRole.System, BuildImmutableSystemPrompt(tools.Instructions)) };

        foreach (var row in rows)
        {
            if (row.Role == AiMessageRoles.User)
            {
                var content = string.IsNullOrWhiteSpace(row.ContextPreamble) ? row.Content : $"{row.ContextPreamble}\n\n{row.Content}";
                list.Add(new ChatMessage(ChatRole.User, content));
            }
            else if (row.Role == AiMessageRoles.Assistant)
            {
                var msg = new ChatMessage(ChatRole.Assistant, row.Content);
                if (!string.IsNullOrWhiteSpace(row.ToolCallsJson))
                {
                    var calls = JsonSerializer.Deserialize<List<StoredToolCall>>(row.ToolCallsJson) ?? [];
                    foreach (var call in calls)
                    {
                        var args = JsonSerializer.Deserialize<Dictionary<string, object?>>(call.ArgumentsJson) ?? [];
                        msg.Contents.Add(new FunctionCallContent(call.Id, call.Name, args));
                    }
                }
                list.Add(msg);
            }
            else if (row.Role == AiMessageRoles.Tool)
            {
                list.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(row.ToolCallId ?? "", row.Content)]));
            }
        }

        return list;
    }

    private static string BuildImmutableSystemPrompt(string instructions)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(instructions))
            sb.AppendLine(instructions.Trim());
        sb.AppendLine(
            "Every tool description begins with its required permission tier: [Permission: read], [Permission: write], or [Permission: manage]."
        );
        sb.AppendLine(
            "Follow the active permission mode reported in user context notes: in 'read' mode only invoke 'read' tools; in 'write' mode invoke 'read' or 'write' tools; in 'manage' mode all tools are permitted. If a user request requires a higher permission mode, briefly tell them which mode to switch to instead of calling a disallowed tool."
        );
        sb.Append(
            "User context notes may include the ID of the page the user is currently viewing, without its content. Only fetch page content via tools when needed to answer the request."
        );
        return sb.ToString();
    }

    private static string? BuildContextPreamble(AiSession session, Guid? pageId, string modeName)
    {
        if (!session.HasReportedContext)
        {
            var pagePart = pageId is { } id ? $"user is currently viewing page '{id:D}'" : "user is not viewing a specific page";
            return $"[Context: active permission mode is '{modeName}'; {pagePart}.]";
        }

        var updates = new List<string>(2);
        if (!string.Equals(session.LastReportedMode, modeName, StringComparison.Ordinal))
        {
            updates.Add($"user switched permission mode to '{modeName}'");
        }
        if (session.LastReportedPageId != pageId)
        {
            updates.Add(pageId is { } id ? $"user switched to viewing page '{id:D}'" : "user left the page view");
        }

        return updates.Count == 0 ? null : $"[Context update: {string.Join("; ", updates)}.]";
    }

    private static int EstimateTokens(IReadOnlyList<ChatMessage> messages)
    {
        long chars = 0;
        foreach (var message in messages)
        {
            foreach (var content in message.Contents)
            {
                chars += content switch
                {
                    TextContent text => text.Text?.Length ?? 0,
                    FunctionResultContent result => result.Result?.ToString()?.Length ?? 0,
                    FunctionCallContent call => (call.Name?.Length ?? 0) + 32,
                    _ => 0,
                };
            }
        }
        return (int)Math.Min(int.MaxValue, Math.Max(1, chars / 3));
    }

    private static AiSessionSummaryResponse ToSummary(AiSession session) =>
        new(
            session.Id,
            session.NotebookId,
            session.Title,
            session.IsCompacted,
            session.CompactedFromSessionId,
            session.LastInputTokens,
            session.CreatedAtUtc,
            session.UpdatedAtUtc
        );

    private static AiSessionDetailResponse ToDetail(AiSession session, IReadOnlyList<AiMessage> messages) =>
        new(
            session.Id,
            session.NotebookId,
            session.Title,
            session.IsCompacted,
            session.CompactedFromSessionId,
            session.LastInputTokens,
            session.CreatedAtUtc,
            session.UpdatedAtUtc,
            messages
                .Where(m => m.Role == AiMessageRoles.User || (m.Role == AiMessageRoles.Assistant && !string.IsNullOrWhiteSpace(m.Content)))
                .Select(ToMessageResponse)
                .ToArray()
        );

    private static AiMessageResponse ToMessageResponse(AiMessage message)
    {
        IReadOnlyList<string> toolNames = [];
        if (!string.IsNullOrWhiteSpace(message.ToolCallsJson))
        {
            var calls = JsonSerializer.Deserialize<List<StoredToolCall>>(message.ToolCallsJson);
            if (calls is { Count: > 0 })
                toolNames = calls.Select(c => c.Name).ToArray();
        }

        return new(
            message.Id,
            message.Sequence,
            message.Role,
            message.Kind,
            message.Content,
            message.PageId,
            toolNames,
            message.CreatedAtUtc
        );
    }

    private sealed record StoredToolCall(string Id, string Name, string ArgumentsJson);
}
