# Pronunciations — Frontend design

See [requirements](requirements.md) and [backend contracts](backend-design.md).

## Client behavior

The pronunciation popover requests `GET /api/pronunciations/{word}` without a session. The client caches successful responses in memory by trimmed, lowercase word. A failed request does not prevent a later retry.

Playback uses the response's `audioUrl`, falling back to `/api/pronunciations/{word}/audio`. The shared audio player handles play and stop. The browser can reuse immutable audio whether the backend or the optional Media Worker serves it.
