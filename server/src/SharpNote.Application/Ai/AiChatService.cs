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
    public const int MaxMessageLength = 200_000;
    public const int MaxToolCallsPerTurn = 64;
    public const int MaxConcurrentReadOnlyToolCalls = 4;
    public const int MaxToolResultLength = AiToolInvoker.MaxToolResultLength;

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
            return Error.Validation("invalid_request", "NotebookId is required.");

        var trimmedContent = (content ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmedContent))
            return Error.Validation("invalid_request", "Message content cannot be empty.");
        if (trimmedContent.Length > MaxMessageLength)
            return Error.Validation("invalid_request", $"Message exceeds the maximum length of {MaxMessageLength} characters.");
        if (!AiPermissionModes.TryParse(mode, out var parsedMode))
            return Error.Validation("invalid_request", "Invalid AI mode. Allowed values are 'read', 'write', and 'manage'.");

        return Result.Success(new ValidatedAiStreamRequest(notebookId, sessionId, pageId, trimmedContent, parsedMode));
    }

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
        return Result.Success<IReadOnlyList<AiSessionSummaryResponse>>(items.Select(AiMessageMapper.ToSummary).ToArray());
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
        return Result.Success(AiMessageMapper.ToDetail(session, messages));
    }

    public async Task<Result<AiSessionSummaryResponse>> RenameSessionAsync(
        Guid sessionId,
        string? title,
        CancellationToken cancellationToken = default
    )
    {
        if (currentUser.UserId is not { } userId)
            return Result.Failure<AiSessionSummaryResponse>(Error.Unauthorized("unauthorized", "Authentication required."));

        var trimmed = (title ?? string.Empty).Trim().ReplaceLineEndings(" ");
        if (string.IsNullOrEmpty(trimmed))
            return Result.Failure<AiSessionSummaryResponse>(Error.Validation("ai_session_title_invalid", "Session title cannot be empty."));
        if (trimmed.Length > AiSession.MaxTitleLength)
            return Result.Failure<AiSessionSummaryResponse>(
                Error.Validation("ai_session_title_invalid", $"Session title cannot exceed {AiSession.MaxTitleLength} characters.")
            );

        var session = await sessionRepository.FindByIdAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != userId)
            return Result.Failure<AiSessionSummaryResponse>(Error.NotFound("ai_session_not_found", "AI session was not found."));

        session.Rename(trimmed, timeProvider.GetUtcNow());

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure<AiSessionSummaryResponse>(
                Error.Conflict("ai_session_conflict", "This session was modified concurrently. Please try again.")
            );
        }

        return Result.Success(AiMessageMapper.ToSummary(session));
    }

    public async Task<Result> DeleteSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not { } userId)
            return Error.Unauthorized("unauthorized", "Authentication required.");

        var session = await sessionRepository.FindByIdAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != userId)
            return Error.NotFound("ai_session_not_found", "AI session was not found.");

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
            var (newSession, compactionMessage) = await compactor.CompactAsync(session, existingMessages, cancellationToken);
            return Result.Success(AiMessageMapper.ToDetail(newSession, [compactionMessage]));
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
        var client = clientFactory.Create(options.Model);
        var allTools = tools.AllTools;
        var toolsByName = allTools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
        var chatOptions = new ChatOptions
        {
            ModelId = options.Model,
            Tools = allTools.Cast<AITool>().ToList(),
            MaxOutputTokens = options.MaxOutputTokens > 0 ? options.MaxOutputTokens : null,
        };

        for (var turn = 0; turn < options.MaxToolIterations; turn++)
        {
            var calls = new Dictionary<string, FunctionCallContent>(StringComparer.Ordinal);
            var order = new List<string>();
            var text = new StringBuilder();
            var reasoningItems = new List<ReasoningItemBuffer>();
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

                foreach (var reasoningContent in update.Contents.OfType<TextReasoningContent>())
                {
                    var itemId = AiMessageMapper.ExtractReasoningItemId(reasoningContent);
                    var hasText = !string.IsNullOrEmpty(reasoningContent.Text);
                    var hasProtected = !string.IsNullOrEmpty(reasoningContent.ProtectedData);
                    if (!hasText && !hasProtected && string.IsNullOrEmpty(itemId))
                        continue;

                    ReasoningItemBuffer current;
                    if (
                        reasoningItems.Count == 0
                        || ShouldStartNewReasoningItem(reasoningItems[^1], itemId, reasoningContent.ProtectedData, hasText)
                    )
                    {
                        current = new ReasoningItemBuffer();
                        reasoningItems.Add(current);
                    }
                    else
                    {
                        current = reasoningItems[^1];
                    }

                    if (hasText)
                    {
                        current.Text.Append(reasoningContent.Text);
                        yield return new("reasoning.delta", new { text = reasoningContent.Text });
                    }
                    if (hasProtected)
                        current.ProtectedData = reasoningContent.ProtectedData;
                    if (!string.IsNullOrEmpty(itemId))
                        current.ReasoningItemId = itemId;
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

            var assistantText = text.ToString();
            var storedReasoningItems = reasoningItems
                .Select(item => new StoredReasoningItem(
                    item.Text.Length > 0 ? item.Text.ToString() : null,
                    item.ProtectedData,
                    item.ReasoningItemId
                ))
                .ToList();
            var reasoningTextParts = storedReasoningItems.Where(i => !string.IsNullOrEmpty(i.Text)).Select(i => i.Text!).ToList();
            var assistantReasoning = reasoningTextParts.Count > 0 ? string.Join("\n\n", reasoningTextParts) : null;
            var reasoningProtectedData = AiMessageMapper.SerializeReasoningData(storedReasoningItems, options.Model, options.BaseUrl);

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
                timeProvider.GetUtcNow(),
                assistantReasoning,
                reasoningProtectedData
            );
            sessionRepository.AddMessage(assistantRow);

            var latestInputTokens = observedInputTokens is > 0
                ? (int)Math.Min(int.MaxValue, observedInputTokens.Value)
                : AiMessageMapper.EstimateTokens(chatMessages);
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

            await SaveOrThrowConflictAsync(cancellationToken);

            var index = 0;
            while (index < order.Count)
            {
                if (IsEligibleParallelReadOnlyCall(index, order, calls, mode))
                {
                    var batchEnd = index + 1;
                    while (batchEnd < order.Count && IsEligibleParallelReadOnlyCall(batchEnd, order, calls, mode))
                    {
                        batchEnd++;
                    }

                    if (batchEnd - index > 1)
                    {
                        var batchCount = batchEnd - index;
                        for (var i = index; i < batchEnd; i++)
                        {
                            var id = order[i];
                            var call = calls[id];
                            var toolName = call.Name ?? "";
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
                        }

                        var batchResults = new (string Result, bool IsError)[batchCount];
                        await Parallel.ForEachAsync(
                            Enumerable.Range(0, batchCount),
                            new ParallelOptions
                            {
                                MaxDegreeOfParallelism = MaxConcurrentReadOnlyToolCalls,
                                CancellationToken = cancellationToken,
                            },
                            async (offset, ct) =>
                            {
                                var call = calls[order[index + offset]];
                                var toolName = call.Name ?? "";
                                batchResults[offset] = await toolInvoker.ExecuteAsync(toolsByName, toolName, call.Arguments, mode, ct);
                            }
                        );

                        for (var offset = 0; offset < batchCount; offset++)
                        {
                            var id = order[index + offset];
                            var toolName = calls[id].Name ?? "";
                            var (result, _) = batchResults[offset];

                            chatMessages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(id, result)]));
                            sessionRepository.AddMessage(
                                AiMessage.CreateTool(session.Id, nextSequence++, id, toolName, result, timeProvider.GetUtcNow())
                            );
                        }

                        await SaveOrThrowConflictAsync(CancellationToken.None);

                        for (var offset = 0; offset < batchCount; offset++)
                        {
                            var id = order[index + offset];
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

                        index = batchEnd;
                        continue;
                    }
                }

                var singleId = order[index];
                var singleCall = calls[singleId];
                var singleToolName = singleCall.Name ?? "";
                string singleResult;
                bool singleIsError;

                if (index >= MaxToolCallsPerTurn)
                {
                    singleResult = JsonSerializer.Serialize(
                        new { error = $"Maximum of {MaxToolCallsPerTurn} tool calls per turn exceeded." }
                    );
                    singleIsError = true;
                }
                else
                {
                    var args = singleCall.Arguments is { Count: > 0 } ? JsonSerializer.Serialize(singleCall.Arguments) : "{}";
                    yield return new(
                        "tool.started",
                        new
                        {
                            id = singleId,
                            name = singleToolName,
                            arguments = args,
                        }
                    );

                    (singleResult, singleIsError) = await toolInvoker.ExecuteAsync(
                        toolsByName,
                        singleToolName,
                        singleCall.Arguments,
                        mode,
                        cancellationToken
                    );
                }

                chatMessages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(singleId, singleResult)]));
                sessionRepository.AddMessage(
                    AiMessage.CreateTool(session.Id, nextSequence++, singleId, singleToolName, singleResult, timeProvider.GetUtcNow())
                );
                await SaveOrThrowConflictAsync(CancellationToken.None);

                if (index < MaxToolCallsPerTurn)
                {
                    yield return new(
                        "tool.finished",
                        new
                        {
                            id = singleId,
                            name = singleToolName,
                            isError = singleIsError,
                        }
                    );
                }

                index++;
            }
        }

        yield return new(
            "run.completed",
            new
            {
                sessionId = session.Id,
                inputTokens = session.LastInputTokens,
                compactThresholdTokens = options.CompactThresholdTokens,
                limitReached = true,
            }
        );
    }

    private bool IsEligibleParallelReadOnlyCall(
        int index,
        List<string> order,
        Dictionary<string, FunctionCallContent> calls,
        AiPermissionMode mode
    )
    {
        if (index >= MaxToolCallsPerTurn)
            return false;

        var toolName = calls[order[index]].Name ?? "";
        return tools.IsToolReadOnly(toolName) && tools.IsToolAllowed(toolName, mode);
    }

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

    private sealed class ReasoningItemBuffer
    {
        public StringBuilder Text { get; } = new();
        public string? ProtectedData { get; set; }
        public string? ReasoningItemId { get; set; }
    }

    private static bool ShouldStartNewReasoningItem(
        ReasoningItemBuffer current,
        string? incomingItemId,
        string? incomingProtectedData,
        bool hasIncomingText
    )
    {
        if (
            !string.IsNullOrEmpty(incomingItemId)
            && !string.IsNullOrEmpty(current.ReasoningItemId)
            && !string.Equals(incomingItemId, current.ReasoningItemId, StringComparison.Ordinal)
        )
        {
            return true;
        }

        if (
            !string.IsNullOrEmpty(incomingProtectedData)
            && !string.IsNullOrEmpty(current.ProtectedData)
            && !string.Equals(incomingProtectedData, current.ProtectedData, StringComparison.Ordinal)
        )
        {
            return true;
        }

        return hasIncomingText
            && !string.IsNullOrEmpty(current.ProtectedData)
            && (string.IsNullOrEmpty(incomingItemId) || !string.Equals(incomingItemId, current.ReasoningItemId, StringComparison.Ordinal));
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
