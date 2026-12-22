# MCP file uploads — frontend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Backend design](backend-design.md) · [Architecture](../../architecture.md)

**Proposed design:** FILE-03, FILE-04

## Scope: external client only

This is an authorization boundary, not a completed web upload design. The local MCP client (for example, Pi) reads files from the user's device. No SharpNote browser component is required for the flow discussed so far.

## Client flow

1. Request an upload ticket using the client's OAuth or PAT permissions.
2. Pass the short-lived upload instructions to a local HTTP tool such as `curl`, not the long-lived credential.
3. Reuse the ticket for multiple files until its fixed expiry. Keep independent file references. One failed file does not consume the ticket.
4. Request another ticket after expiry. Uploading a file does not create a note.

See the [proposed transfer contract](backend-design.md). File parsing, note creation, any web UI and final transport details are deferred until the upload feature review.
