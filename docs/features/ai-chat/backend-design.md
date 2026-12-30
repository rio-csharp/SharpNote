# AI Chat — Backend design

See [requirements](requirements.md) and [architecture](../../architecture.md).

## Contracts and invariants

| Decision | Contract |
| --- | --- |
| AI-T01 | Keep the immutable system prompt fixed, append permission-mode and active-page changes via `ContextPreamble` on user messages, and keep `AllTools` sorted ordinally by name and sent in full across every turn. |
| AI-T02 | In `AiSessionCompactor.CompactAsync`, send the same `Tools = tools.AllTools` as normal chat turns with `ToolMode = ChatToolMode.None` so compaction reuses the cached prompt prefix without invoking tools. |
| AI-T03 | Persist `assistantRow` and each completed `tool` message as execution proceeds (not solely after the full batch completes), ensuring cancellations or mid-batch errors never drop history for side effects that already ran. |
| AI-T04 | Return a clean continuation notice/event when `MaxToolIterations` is reached instead of throwing an unhandled error after persisting the final tool results. |
| AI-T05 | Expose `PUT /api/ai/sessions/{sessionId}/title` to rename a session (owner only, trimmed non-empty title) and `DELETE /api/ai/sessions/{sessionId}` to permanently delete a session (owner only; clear or handle `CompactedFromSessionId` foreign key references safely without deleting continuation sessions). |
| AI-T06 | Keep `SharpNoteToolRegistry.ToolInstructions` strictly synchronized with the active tool catalog and block/storage contracts (no references to removed tools such as `sign_media_urls`; reflect required `notebookId` on `create_media_upload_ticket` and omitted empty `marks`). |
| AI-T07 | Retain `RateLimiterExtensions.AiPolicy`; default `MaxToolIterations = 64`, `MaxToolCallsPerTurn = 64`, `CompactThresholdTokens = 750_000`, `MaxOutputTokens = 0` (provider default), `MaxToolResultLength = 512_000`, and `MaxMessageLength = 200_000`. |
| AI-T08 | Execute every AI tool invocation inside its own `AsyncServiceScope` via `IServiceScopeFactory` (`AiToolInvoker`, passing `scope.ServiceProvider` in `AIFunctionArguments.Services`) so each tool call gets an isolated `DbContext` and `UnitOfWork`, preventing failed tool mutations from leaking into subsequent `AiChatService` message saves. |
| AI-T09 | Serialize writes to a session across API replicas using a nonblocking PostgreSQL advisory lock keyed by user and session. Acquire before reading history or publishing a new session, including automatic continuations. A run holds one connection but no long transaction until request disposal. Competing writes return HTTP 409 (`ai_session_busy`) before streaming; reads stay available. Deleting a compacted session also locks its direct continuations because `ON DELETE SET NULL` updates their row versions. |

## REST surface

- `GET /api/notebooks/{notebookId}/ai/sessions`
- `GET /api/ai/sessions/{sessionId}`
- `PUT /api/ai/sessions/{sessionId}/title` (`{ title }`)
- `DELETE /api/ai/sessions/{sessionId}` (`204`)
- `POST /api/notebooks/{notebookId}/ai/sessions/{sessionId}/compact`
- `POST /api/ai/chat/stream` (SSE)
