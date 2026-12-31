# AI Chat — Requirements

## AI-01 — Core notebook assistant

SharpNote provides a built-in AI chat scoped to a notebook for authenticated users who can read that notebook. Conversations are organized into per-user sessions tied to a notebook, supporting streaming responses and tool execution under the active permission mode (`read`, `write`, or `manage`).

- Tools enforce the caller's permission mode and underlying resource rights; the model must never exceed the active mode.
- Only one request may write to a session at a time. Other devices may still read its saved history. If a send is rejected because the session is busy, keep the unsent text in the input.
- Conversations support session creation, listing, viewing, renaming, deleting, and compaction into a continuation session.
- Deleting a session permanently removes that session and its messages without deleting sibling or continuation sessions.

**Acceptance:** Verify a user can start a session, rename it, view its history, compact it, continue in the new session while the original history is read-only, and delete either session without breaking the other. Verify a tool requiring `write` or `manage` is rejected in `read` mode.

## AI-02 — Prefix stability and durable tool execution

SharpNote keeps the prompt prefix stable across turns and during compaction so providers can reuse cached prefixes. Every completed tool call and its preceding assistant message are persisted as execution proceeds, even if a later tool call fails or the user cancels the stream.

When a single turn reaches the maximum tool-call iteration limit, the assistant stops cleanly with a clear continuation prompt rather than failing with an opaque error.

**Acceptance:** Compact a long session and verify the compaction request preserves the immutable system prompt and full tool schema with tool execution disabled. Trigger two tool calls where the first mutates a note and the second fails or is canceled; the first call and its result remain recorded in session history. Reach the iteration limit; the user sees a clean pause message and can continue in the next message.
