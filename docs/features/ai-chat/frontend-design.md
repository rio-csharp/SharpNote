# AI Chat — Frontend design

See [requirements](requirements.md) and [backend contracts](backend-design.md). Use generated API types from `@core/api` after running `npm run api:types`.

## Client responsibilities

- Add session rename and delete actions in the AI chat session list/header backed by `PUT /api/ai/sessions/{sessionId}/title` and `DELETE /api/ai/sessions/{sessionId}` in `clients/web/src/core/ai/ai-api.ts`.
- Pin the session ID and title when opening the delete confirmation and pause sync until it closes; keep rename inline or via a minimal dialog with validation errors shown directly.
- While the AI panel and browser tab are visible and idle, check session summaries five seconds after the previous check finishes. Compare the active session against the last loaded detail, not the latest summary, so a local send or rename cannot hide remote messages. If the active session drops out of the latest 50, check its detail before clearing it and recheck at one-minute intervals while off-list. Preserve unsent input and cancel stale reads on local activity. Pause offline, check on return, and double the interval on errors up to one minute. This syncs persisted messages, not live token deltas.
- Handle the clean iteration-limit continuation message from the SSE stream without rendering it as a fatal error.
