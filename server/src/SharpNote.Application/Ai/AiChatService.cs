using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Ai;

namespace SharpNote.Application.Ai;

public sealed class AiChatService(
    IAiToolProvider tools,
    IAiChatClientFactory clientFactory,
    AiOptions options,
    IAiSessionRepository sessionRepository,
    IUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    INotebookAccessResolver notebookAccess,
    TimeProvider timeProvider,
    AiToolInvoker toolInvoker,
    AiSessionCompactor compactor
)
{
    internal static readonly Error SessionBusy = Error.Conflict(
        "ai_session_busy",
        "This session is already busy. Please wait and try again."
    );

    public const int MaxMessageLength = 200_000;
    public const int MaxToolCallsPerTurn = 64;
    public const int MaxConcurrentReadOnlyToolCalls = 4;
    public const int MaxToolResultLength = AiToolInvoker.MaxToolResultLength;

    private sealed class StreamRunState(
        AiSession session,
        List<ChatMessage> chatMessages,
        IReadOnlyDictionary<string, AIFunction> toolsByName,
        AiPermissionMode mode,
        int nextSequence
    )
    {
        public AiSession Session { get; } = session;

        public List<ChatMessage> ChatMessages { get; } = chatMessages;

        public IReadOnlyDictionary<string, AIFunction> ToolsByName { get; } = toolsByName;

        public AiPermissionMode Mode { get; } = mode;

        public int NextSequence { get; set; } = nextSequence;
    }

    public bool IsConfigured => options.Enabled && !string.IsNullOrWhiteSpace(options.ApiKey) && !string.IsNullOrWhiteSpace(options.Model);

    public static Result<ValidatedAiStreamRequest> ValidateStreamRequest(
        Guid notebookId,
        Guid? sessionId,
        Guid? pageId,
        string? content,
        string? mode
    )
    {
        if (notebookId == Guid.Empty)
        {
            return Error.Validation("invalid_request", "NotebookId is required.");
        }

        var trimmedContent = (content ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmedContent))
        {
            return Error.Validation("invalid_request", "Message content cannot be empty.");
        }

        if (trimmedContent.Length > MaxMessageLength)
        {
            return Error.Validation("invalid_request", $"Message exceeds the maximum length of {MaxMessageLength} characters.");
        }

        if (!AiPermissionModes.TryParse(mode, out var parsedMode))
        {
            return Error.Validation("invalid_request", "Invalid AI mode. Allowed values are 'read', 'write', and 'manage'.");
        }

        return Result.Success(new ValidatedAiStreamRequest(notebookId, sessionId, pageId, trimmedContent, parsedMode));
    }

    public async Task<Result<IReadOnlyList<AiSessionSummaryResponse>>> ListSessionsAsync(
        Guid notebookId,
        CancellationToken cancellationToken = default
    )
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("unauthorized", "Authentication required.");
        }

        var access = await notebookAccess.RequireReadAsync(notebookId, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        var items = await sessionRepository.ListByNotebookAsync(userId, notebookId, cancellationToken);
        return Result.Success<IReadOnlyList<AiSessionSummaryResponse>>(items.Select(AiMessageMapper.ToSummary).ToArray());
    }

    public async Task<Result<AiSessionDetailResponse>> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var owned = await RequireOwnedSessionAsync(sessionId, cancellationToken, requireNotebookRead: true);
        if (!owned.IsSuccess)
        {
            return owned.Error;
        }

        var session = owned.Value!;
        var messages = await sessionRepository.ListMessagesAsync(session.Id, cancellationToken);
        return Result.Success(AiMessageMapper.ToDetail(session, messages));
    }

    public async Task<Result<AiSessionSummaryResponse>> RenameSessionAsync(
        Guid sessionId,
        string? title,
        CancellationToken cancellationToken = default
    )
    {
        if (currentUser.UserId is null)
        {
            return Error.Unauthorized("unauthorized", "Authentication required.");
        }

        var trimmed = (title ?? string.Empty).Trim().ReplaceLineEndings(" ");
        if (string.IsNullOrEmpty(trimmed))
        {
            return Error.Validation("ai_session_title_invalid", "Session title cannot be empty.");
        }

        if (trimmed.Length > AiSession.MaxTitleLength)
        {
            return Error.Validation("ai_session_title_invalid", $"Session title cannot exceed {AiSession.MaxTitleLength} characters.");
        }

        var owned = await RequireOwnedSessionAsync(sessionId, cancellationToken, forWrite: true);
        if (!owned.IsSuccess)
        {
            return owned.Error;
        }

        var session = owned.Value!;
        session.Rename(trimmed, timeProvider.GetUtcNow());

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Error.Conflict("ai_session_conflict", "This session was modified concurrently. Please try again.");
        }

        return Result.Success(AiMessageMapper.ToSummary(session));
    }

    public async Task<Result> DeleteSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var owned = await RequireOwnedSessionAsync(sessionId, cancellationToken, forWrite: true);
        if (!owned.IsSuccess)
        {
            return owned.Error;
        }

        var session = owned.Value!;
        if (session.IsCompacted)
        {
            // ON DELETE SET NULL also changes the continuation's xmin.
            foreach (var id in await sessionRepository.ListContinuationIdsAsync(sessionId, cancellationToken))
            {
                if (!await sessionRepository.TryLockForRequestAsync(session.UserId, id, cancellationToken))
                    return SessionBusy;
            }
        }

        sessionRepository.RemoveSession(session);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<AiSessionDetailResponse>> CompactSessionAsync(
        Guid notebookId,
        Guid sessionId,
        CancellationToken cancellationToken = default
    )
    {
        if (!IsConfigured)
        {
            return Error.Unexpected("ai_not_configured", "AI is not configured.");
        }

        var owned = await RequireOwnedSessionAsync(
            sessionId,
            cancellationToken,
            expectedNotebookId: notebookId,
            requireNotebookRead: true,
            forWrite: true
        );
        if (!owned.IsSuccess)
        {
            return owned.Error;
        }

        var session = owned.Value!;
        if (session.IsCompacted)
        {
            return Error.Conflict("ai_session_compacted", "This session has already been compacted.");
        }

        var existingMessages = await sessionRepository.ListMessagesAsync(session.Id, cancellationToken);
        if (existingMessages.Count == 0)
        {
            return Error.Validation("ai_session_empty", "Cannot compact an empty session.");
        }

        try
        {
            var (newSession, compactionMessage) = await compactor.CompactAsync(session, existingMessages, cancellationToken);
            return Result.Success(AiMessageMapper.ToDetail(newSession, [compactionMessage]));
        }
        catch (Exception ex) when (ex is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            return Error.Conflict("ai_session_conflict", "This session was modified concurrently. Please try again.");
        }
    }

    public async Task<Result<PreparedAiStream>> PrepareStreamAsync(
        Guid notebookId,
        Guid? sessionId,
        CancellationToken cancellationToken = default
    )
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("unauthorized", "Authentication required.");
        }

        var access = await notebookAccess.RequireReadAsync(notebookId, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        if (sessionId is not { } existingId)
        {
            return Result.Success(new PreparedAiStream(userId, notebookId, null, []));
        }

        if (!await sessionRepository.TryLockForRequestAsync(userId, existingId, cancellationToken))
            return SessionBusy;

        var found = await sessionRepository.FindByIdAsync(existingId, cancellationToken);
        if (found is null || found.UserId != userId || found.NotebookId != notebookId)
        {
            return Error.NotFound("ai_session_not_found", "AI session was not found.");
        }

        if (found.IsCompacted)
        {
            return Error.Conflict(
                "ai_session_compacted",
                "This session has been compacted and is read-only. Please continue in the new session."
            );
        }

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
        {
            throw new AiChatException("AI is not configured.");
        }

        var prepared = await PrepareStreamAsync(notebookId, sessionId, cancellationToken);
        if (prepared.Error is not null)
        {
            throw new AiChatException(prepared.Error.Message);
        }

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
        {
            throw new AiChatException("AI is not configured.");
        }

        var (session, persistedMessages) = await PrepareSessionAsync(prepared, content, cancellationToken);
        yield return new("session.ready", new { sessionId = session.Id, title = session.Title });

        if (ShouldAutoCompact(session, persistedMessages))
        {
            var previousSessionId = session.Id;
            yield return new("session.compacting", new { sessionId = previousSessionId });
            var (newSession, compactionMessage) = await compactor.CompactAsync(session, persistedMessages, cancellationToken);
            session = newSession;
            persistedMessages = [compactionMessage];
            yield return new(
                "session.compacted",
                new
                {
                    previousSessionId,
                    sessionId = session.Id,
                    title = session.Title,
                    message = AiMessageMapper.ToMessageResponse(compactionMessage),
                }
            );
        }

        var state = await AppendUserMessageAndBuildStateAsync(session, persistedMessages, content, pageId, mode, cancellationToken);
        var client = clientFactory.Create(options.Model);
        var chatOptions = new ChatOptions
        {
            ModelId = options.Model,
            Tools = tools.AllTools.Cast<AITool>().ToList(),
            MaxOutputTokens = options.MaxOutputTokens > 0 ? options.MaxOutputTokens : null,
        };

        for (var turn = 0; turn < options.MaxToolIterations; turn++)
        {
            var calls = new Dictionary<string, FunctionCallContent>(StringComparer.Ordinal);
            var order = new List<string>();
            var text = new StringBuilder();
            var reasoning = new ReasoningItemAccumulator();
            long? observedInputTokens = null;

            await foreach (var update in client.GetStreamingResponseAsync(state.ChatMessages, chatOptions, cancellationToken))
            {
                foreach (var error in update.Contents.OfType<ErrorContent>())
                {
                    throw new AiChatException(error.Message ?? "The model returned an error.");
                }

                foreach (var usage in update.Contents.OfType<UsageContent>())
                {
                    if (usage.Details.InputTokenCount is > 0)
                    {
                        observedInputTokens = usage.Details.InputTokenCount;
                    }
                }

                foreach (var reasoningContent in update.Contents.OfType<TextReasoningContent>())
                {
                    if (reasoning.TryAppend(reasoningContent, out var deltaText) && deltaText is not null)
                    {
                        yield return new("reasoning.delta", new { text = deltaText });
                    }
                }

                foreach (var textContent in update.Contents.OfType<TextContent>())
                {
                    if (string.IsNullOrEmpty(textContent.Text))
                    {
                        continue;
                    }

                    text.Append(textContent.Text);
                    yield return new("text.delta", new { text = textContent.Text });
                }

                CollectFunctionCalls(update, calls, order);
            }

            RecordAssistantTurn(state, text.ToString(), reasoning, order, calls, observedInputTokens);
            await SaveOrThrowConflictAsync(cancellationToken);

            if (order.Count == 0)
            {
                yield return new(
                    "run.completed",
                    new
                    {
                        sessionId = state.Session.Id,
                        inputTokens = state.Session.LastInputTokens,
                        compactThresholdTokens = options.CompactThresholdTokens,
                    }
                );
                yield break;
            }

            var index = 0;
            while (index < order.Count)
            {
                var batchEnd = FindParallelReadOnlyBatchEnd(index, order, calls, mode);
                if (batchEnd - index > 1)
                {
                    await foreach (var ev in ExecuteParallelToolBatchAsync(state, order, calls, index, batchEnd, cancellationToken))
                    {
                        yield return ev;
                    }

                    index = batchEnd;
                    continue;
                }

                var callId = order[index];
                await foreach (var ev in ExecuteSingleToolAsync(state, callId, calls[callId], index, cancellationToken))
                {
                    yield return ev;
                }

                index++;
            }
        }

        yield return new(
            "run.completed",
            new
            {
                sessionId = state.Session.Id,
                inputTokens = state.Session.LastInputTokens,
                compactThresholdTokens = options.CompactThresholdTokens,
                limitReached = true,
            }
        );
    }

    private async Task<Result<AiSession>> RequireOwnedSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken,
        Guid? expectedNotebookId = null,
        bool requireNotebookRead = false,
        bool forWrite = false
    )
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("unauthorized", "Authentication required.");
        }

        if (expectedNotebookId is { } notebookId && requireNotebookRead)
        {
            var preAccess = await notebookAccess.RequireReadAsync(notebookId, cancellationToken);
            if (preAccess.Error is not null)
            {
                return preAccess.Error;
            }
        }

        if (forWrite && !await sessionRepository.TryLockForRequestAsync(userId, sessionId, cancellationToken))
            return SessionBusy;

        var session = await sessionRepository.FindByIdAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != userId || (expectedNotebookId is { } expectedId && session.NotebookId != expectedId))
        {
            return Error.NotFound("ai_session_not_found", "AI session was not found.");
        }

        if (expectedNotebookId is null && requireNotebookRead)
        {
            var access = await notebookAccess.RequireReadAsync(session.NotebookId, cancellationToken);
            if (access.Error is not null)
            {
                return access.Error;
            }
        }

        return Result.Success(session);
    }

    private async Task<(AiSession Session, IReadOnlyList<AiMessage> Messages)> PrepareSessionAsync(
        PreparedAiStream prepared,
        string content,
        CancellationToken cancellationToken
    )
    {
        if (prepared.Session is not null)
        {
            return (prepared.Session, prepared.ExistingMessages);
        }

        var session = AiSession.Create(prepared.UserId, prepared.NotebookId, content, timeProvider.GetUtcNow());
        if (!await sessionRepository.TryLockForRequestAsync(session.UserId, session.Id, cancellationToken))
            throw new AiChatException(SessionBusy.Message);
        sessionRepository.AddSession(session);
        await SaveOrThrowConflictAsync(cancellationToken);
        return (session, []);
    }

    private bool ShouldAutoCompact(AiSession session, IReadOnlyList<AiMessage> persistedMessages) =>
        options.CompactThresholdTokens > 0
        && persistedMessages.Any(m => m.Kind != AiMessageKinds.Compaction)
        && session.LastInputTokens >= options.CompactThresholdTokens;

    private async Task<StreamRunState> AppendUserMessageAndBuildStateAsync(
        AiSession session,
        IReadOnlyList<AiMessage> persistedMessages,
        string content,
        Guid? pageId,
        AiPermissionMode mode,
        CancellationToken cancellationToken
    )
    {
        var modeName = AiPermissionModes.ToName(mode);
        var preamble = AiMessageMapper.BuildContextPreamble(session, pageId, modeName);
        var nextSequence = persistedMessages.Count == 0 ? 1 : persistedMessages[^1].Sequence + 1;
        var userMessage = AiMessage.CreateUser(session.Id, nextSequence++, content, preamble, pageId, timeProvider.GetUtcNow());
        session.RecordContext(pageId, modeName, userMessage.CreatedAtUtc);
        sessionRepository.AddMessage(userMessage);
        await SaveOrThrowConflictAsync(cancellationToken);

        var history = new List<AiMessage>(persistedMessages.Count + 1);
        history.AddRange(persistedMessages);
        history.Add(userMessage);

        var chatMessages = AiMessageMapper.BuildChatMessages(tools.Instructions, history, options.Model, options.BaseUrl);
        var toolsByName = tools.AllTools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
        return new StreamRunState(session, chatMessages, toolsByName, mode, nextSequence);
    }

    private void RecordAssistantTurn(
        StreamRunState state,
        string assistantText,
        ReasoningItemAccumulator reasoning,
        List<string> order,
        Dictionary<string, FunctionCallContent> calls,
        long? observedInputTokens
    )
    {
        var (storedReasoningItems, assistantReasoning, reasoningProtectedData) = reasoning.Build(options.Model, options.BaseUrl);

        var assistantMessage = new ChatMessage(ChatRole.Assistant, []);
        foreach (var item in storedReasoningItems)
        {
            assistantMessage.Contents.Add(AiMessageMapper.ToReasoningContent(item));
        }

        if (!string.IsNullOrEmpty(assistantText) || (order.Count == 0 && assistantMessage.Contents.Count == 0))
        {
            assistantMessage.Contents.Add(new TextContent(assistantText));
        }

        var storedCalls = new List<StoredToolCall>(order.Count);
        foreach (var id in order)
        {
            var call = calls[id];
            var callName = call.Name ?? "unknown";
            assistantMessage.Contents.Add(new FunctionCallContent(id, callName, call.Arguments));
            storedCalls.Add(new StoredToolCall(id, callName, SerializeArguments(call.Arguments)));
        }

        state.ChatMessages.Add(assistantMessage);

        var assistantRow = AiMessage.CreateAssistant(
            state.Session.Id,
            state.NextSequence++,
            assistantText,
            storedCalls.Count > 0 ? JsonSerializer.Serialize(storedCalls) : null,
            timeProvider.GetUtcNow(),
            assistantReasoning,
            reasoningProtectedData
        );
        sessionRepository.AddMessage(assistantRow);

        var latestInputTokens = observedInputTokens is > 0
            ? (int)Math.Min(int.MaxValue, observedInputTokens.Value)
            : AiMessageMapper.EstimateTokens(state.ChatMessages);
        state.Session.RecordTokenUsage(latestInputTokens, timeProvider.GetUtcNow());
    }

    private async IAsyncEnumerable<AiStreamEvent> ExecuteParallelToolBatchAsync(
        StreamRunState state,
        List<string> order,
        Dictionary<string, FunctionCallContent> calls,
        int startIndex,
        int endIndex,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        var batchCount = endIndex - startIndex;
        for (var i = startIndex; i < endIndex; i++)
        {
            var id = order[i];
            var call = calls[id];
            yield return new(
                "tool.started",
                new
                {
                    id,
                    name = call.Name ?? "",
                    arguments = SerializeArguments(call.Arguments),
                }
            );
        }

        var batchResults = new (string? Result, bool IsError)[batchCount];
        try
        {
            await Parallel.ForEachAsync(
                Enumerable.Range(0, batchCount),
                new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrentReadOnlyToolCalls, CancellationToken = cancellationToken },
                async (offset, ct) =>
                {
                    var call = calls[order[startIndex + offset]];
                    var toolName = call.Name ?? "";
                    batchResults[offset] = await toolInvoker.ExecuteAsync(state.ToolsByName, toolName, call.Arguments, state.Mode, ct);
                }
            );
        }
        finally
        {
            var firstSequence = state.NextSequence;
            for (var offset = 0; offset < batchCount; offset++)
            {
                var id = order[startIndex + offset];
                var toolName = calls[id].Name ?? "";
                if (batchResults[offset].Result is not { } result)
                    continue;

                state.ChatMessages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(id, result)]));
                sessionRepository.AddMessage(
                    AiMessage.CreateTool(state.Session.Id, state.NextSequence++, id, toolName, result, timeProvider.GetUtcNow())
                );
            }

            if (state.NextSequence != firstSequence)
                await SaveOrThrowConflictAsync(CancellationToken.None);
        }

        for (var offset = 0; offset < batchCount; offset++)
        {
            var id = order[startIndex + offset];
            var toolName = calls[id].Name ?? "";
            var (_, isError) = batchResults[offset];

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
    }

    private async IAsyncEnumerable<AiStreamEvent> ExecuteSingleToolAsync(
        StreamRunState state,
        string callId,
        FunctionCallContent call,
        int callIndex,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        var toolName = call.Name ?? "";
        string result;
        bool isError;

        if (callIndex >= MaxToolCallsPerTurn)
        {
            result = JsonSerializer.Serialize(new { error = $"Maximum of {MaxToolCallsPerTurn} tool calls per turn exceeded." });
            isError = true;
        }
        else
        {
            yield return new(
                "tool.started",
                new
                {
                    id = callId,
                    name = toolName,
                    arguments = SerializeArguments(call.Arguments),
                }
            );

            (result, isError) = await toolInvoker.ExecuteAsync(state.ToolsByName, toolName, call.Arguments, state.Mode, cancellationToken);
        }

        state.ChatMessages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(callId, result)]));
        sessionRepository.AddMessage(
            AiMessage.CreateTool(state.Session.Id, state.NextSequence++, callId, toolName, result, timeProvider.GetUtcNow())
        );
        await SaveOrThrowConflictAsync(CancellationToken.None);

        if (callIndex < MaxToolCallsPerTurn)
        {
            yield return new(
                "tool.finished",
                new
                {
                    id = callId,
                    name = toolName,
                    isError,
                }
            );
        }
    }

    private int FindParallelReadOnlyBatchEnd(
        int startIndex,
        List<string> order,
        Dictionary<string, FunctionCallContent> calls,
        AiPermissionMode mode
    )
    {
        if (!IsEligibleParallelReadOnlyCall(startIndex, order, calls, mode))
        {
            return startIndex;
        }

        var batchEnd = startIndex + 1;
        while (batchEnd < order.Count && IsEligibleParallelReadOnlyCall(batchEnd, order, calls, mode))
        {
            batchEnd++;
        }

        return batchEnd;
    }

    private bool IsEligibleParallelReadOnlyCall(
        int index,
        List<string> order,
        Dictionary<string, FunctionCallContent> calls,
        AiPermissionMode mode
    )
    {
        if (index >= MaxToolCallsPerTurn)
        {
            return false;
        }

        var toolName = calls[order[index]].Name ?? "";
        return tools.IsToolReadOnly(toolName) && tools.IsToolAllowed(toolName, mode);
    }

    private static void CollectFunctionCalls(ChatResponseUpdate update, Dictionary<string, FunctionCallContent> calls, List<string> order)
    {
        foreach (var call in update.Contents.OfType<FunctionCallContent>())
        {
            var id = string.IsNullOrWhiteSpace(call.CallId) ? $"call-{order.Count}" : call.CallId;
            if (calls.TryGetValue(id, out var existing))
            {
                calls[id] = MergeFunctionCall(id, existing, call);
            }
            else
            {
                order.Add(id);
                calls[id] = call;
            }
        }
    }

    private static string SerializeArguments(IDictionary<string, object?>? arguments) =>
        arguments is { Count: > 0 } ? JsonSerializer.Serialize(arguments) : "{}";

    private static FunctionCallContent MergeFunctionCall(string id, FunctionCallContent existing, FunctionCallContent incoming)
    {
        var name = !string.IsNullOrWhiteSpace(incoming.Name) ? incoming.Name : existing.Name;
        IDictionary<string, object?>? arguments;
        if (incoming.Arguments is not { Count: > 0 })
        {
            arguments = existing.Arguments;
        }
        else if (existing.Arguments is not { Count: > 0 })
        {
            arguments = incoming.Arguments;
        }
        else
        {
            var merged = new Dictionary<string, object?>(existing.Arguments, StringComparer.Ordinal);
            foreach (var entry in incoming.Arguments)
            {
                merged[entry.Key] = entry.Value;
            }

            arguments = merged;
        }

        return new FunctionCallContent(id, name, arguments);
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
}
