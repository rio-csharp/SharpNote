using System.Text;
using Microsoft.Extensions.AI;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Domain.Ai;

namespace SharpNote.Application.Ai;

public sealed class AiSessionCompactor(
    IAiToolProvider tools,
    IAiChatClientFactory clientFactory,
    AiOptions options,
    IAiSessionRepository sessionRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
)
{
    private const string DefaultCompactPrompt =
        "Summarize this conversation into a concise, self-contained handoff for the next session. Preserve the user's goals, important notebook/page IDs, key facts and decisions, edits already made, and any remaining tasks. Write clearly in the user's language without meta-commentary.";

    private const string CompactionPreamble =
        "[Compacted context from the previous session. Use this summary as prior conversation memory.]";

    public async Task<(AiSession NewSession, AiMessage CompactionMessage)> CompactAsync(
        AiSession oldSession,
        IReadOnlyList<AiMessage> oldMessages,
        CancellationToken cancellationToken
    )
    {
        var prompt = string.IsNullOrWhiteSpace(options.CompactPrompt) ? DefaultCompactPrompt : options.CompactPrompt.Trim();
        var compactMessages = AiMessageMapper.BuildChatMessages(tools.Instructions, oldMessages, options.Model, options.BaseUrl);
        compactMessages.Add(new ChatMessage(ChatRole.User, prompt));

        var client = clientFactory.Create(options.Model);
        var compactOptions = new ChatOptions
        {
            ModelId = options.Model,
            Tools = tools.AllTools.Cast<AITool>().ToList(),
            ToolMode = ChatToolMode.None,
            MaxOutputTokens = options.MaxOutputTokens > 0 ? options.MaxOutputTokens : null,
        };
        var summaryBuilder = new StringBuilder();
        await foreach (var update in client.GetStreamingResponseAsync(compactMessages, compactOptions, cancellationToken))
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

        if (!await sessionRepository.TryLockForRequestAsync(newSession.UserId, newSession.Id, cancellationToken))
            throw new AiChatException(AiChatService.SessionBusy.Message);
        sessionRepository.AddSession(newSession);
        sessionRepository.AddMessage(compactionMessage);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return (newSession, compactionMessage);
    }
}
