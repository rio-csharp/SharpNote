# AI Chat — Frontend design

See [requirements](requirements.md) and [backend contracts](backend-design.md). Use generated API types from `@core/api` after running `npm run api:types`.

## Client responsibilities

- Add session rename and delete actions in the AI chat session list/header backed by `PUT /api/ai/sessions/{sessionId}/title` and `DELETE /api/ai/sessions/{sessionId}` in `clients/web/src/core/ai/ai-api.ts`.
- Confirm destructive session deletion before issuing the request; keep rename inline or via a minimal dialog with validation errors shown directly.
- Handle the clean iteration-limit continuation message from the SSE stream without rendering it as a fatal error.
