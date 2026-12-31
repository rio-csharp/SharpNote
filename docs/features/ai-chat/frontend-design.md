# AI Chat — Frontend design

See [requirements](requirements.md) and [backend contracts](backend-design.md). See [API contract rules](../../../AGENTS.md#code-and-contracts) for generated types.

## Local actions

- Rename reports validation errors in the editing UI. Delete confirmation captures the session ID and title when it opens, so a change on another device cannot redirect the action.
- A send rejected because the session is busy, missing or already compacted restores the unsent input. The client does not automatically resend it.
- `run.completed` with `limitReached: true` is a pause, not a failed stream. The user can continue with another message.

## Cross-device history

The stream shows live output on the sending device. Other devices sync saved messages, not token deltas.

- While the panel and tab are visible, online and idle, the next summary check starts five seconds after the previous one finishes. Checks never overlap. Errors double the delay up to one minute. Sync pauses while hidden or offline and checks again on return.
- Local actions cancel stale reads. Sync pauses during rename and delete confirmation. A history refresh never replaces unsent input.
- Compare the active summary with the last **loaded detail**, not the last summary. A local send or rename can refresh the list before the client has seen remote messages. When a remote compaction appears, follow its listed continuation if available.
- The list contains only the latest 50 sessions. If an active session drops out, check its detail before clearing it. Keep a readable session visible and recheck it at one-minute intervals while off the list. Only `ai_session_not_found` confirms that it is gone.
