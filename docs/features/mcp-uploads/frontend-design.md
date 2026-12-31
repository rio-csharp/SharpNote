# MCP file uploads — frontend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Backend design](backend-design.md) · [Architecture](../../architecture.md)

**Scope:** FILE-03, FILE-04 (product draft)

## Scope: external client only

The local MCP client (for example, Pi) reads files from the user's device. This flow does not require a SharpNote browser component.

## Client flow

1. Call `create_media_upload_ticket` with the target `notebookId` and optional `kind` using a write-enabled OAuth grant or PAT.
2. Pass the short-lived upload instructions to a local HTTP tool such as `curl`, not the long-lived credential.
3. Reuse the ticket for multiple files until its fixed expiry. Keep independent file references. One failed file does not consume the ticket.
4. Request another ticket after expiry. Uploading a file does not create a note.

The [current HTTP transfer](backend-design.md) uses one multipart request per file. Use the returned instructions rather than hard-coding the transport. Final transport choices, file parsing, note creation and any web UI remain deferred for review.
