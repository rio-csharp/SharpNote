# AI Chat — Backend design

See [requirements](requirements.md) and [architecture](../../architecture.md).

## Contracts and invariants

| Decision | Contract |
| --- | --- |
| AI-T01 | The system prompt and full tool list (sorted by ordinal name) form a stable prefix. Changes to permission mode and active page travel in the user message's `ContextPreamble`, not in a rewritten system prompt. |
| AI-T02 | Compaction uses the same prefix and tool list with `ChatToolMode.None`. Only a nonempty summary can start a continuation. The original becomes read-only for chat in the same save that creates the continuation and its summary. |
| AI-T03 | Save the assistant message before executing its tools. Each completed tool result must survive cancellation or a later failure. Persist results before emitting `tool.finished`; never replay writes just because a stream ended. |
| AI-T04 | At `MaxToolIterations`, the stream ends with `run.completed` and `limitReached: true` after saving the final tool results. |
| AI-T05 | Only the session owner may rename or delete it. Titles must be nonempty after trimming. Deletion removes the session and its messages; direct continuations survive with `CompactedFromSessionId` set to null. |
| AI-T06 | The instructions and tool catalog describe the same [block](../blocks/backend-design.md) and [upload](../mcp-uploads/backend-design.md) contracts. For example, empty marks may be omitted and `create_media_upload_ticket` requires a notebook ID. |
| AI-T07 | Streaming and explicit compaction use `AiPolicy`. Defaults: `MaxToolIterations = 64`, `MaxToolCallsPerTurn = 64`, `CompactThresholdTokens = 750_000`, `MaxOutputTokens = 0` (provider default), `MaxToolResultLength = 512_000`, and `MaxMessageLength = 200_000`. |
| AI-T08 | Each tool invocation has its own service scope, database context and unit of work. A failed tool's pending changes cannot leak into a chat history save. Consecutive eligible read-only calls can run in parallel; writes run sequentially. |
| AI-T09 | Serialize writes to a session across API replicas using a nonblocking PostgreSQL advisory lock keyed by user and session. Acquire before reading history or publishing a new session, including automatic continuations. A run holds one connection but no long transaction until request disposal. Competing writes return HTTP 409 (`ai_session_busy`) before streaming; reads stay available. Deleting a compacted session also locks its direct continuations because `ON DELETE SET NULL` updates their row versions. |

For AI-T03, parallel reads have the same durability guarantee as sequential calls. Once all workers stop, save completed results once in request order, skipping unfinished calls. Skip the save if none completed. Use a non-cancellable save before emitting `tool.finished` or propagating cancellation or failure.

## REST surface

- `GET /api/notebooks/{notebookId}/ai/sessions` (latest 50 summaries)
- `GET /api/ai/sessions/{sessionId}`
- `PUT /api/ai/sessions/{sessionId}/title` (`{ title }`)
- `DELETE /api/ai/sessions/{sessionId}` (`204`)
- `POST /api/notebooks/{notebookId}/ai/sessions/{sessionId}/compact`
- `POST /api/ai/chat/stream` (SSE)
