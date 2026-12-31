# MCP file uploads — backend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Architecture](../../architecture.md)

**Scope:** FILE-03, FILE-04 (product draft)

**Access boundary:** A temporary ticket permits uploads to one notebook, not reads, deletion or storage administration. Its signing key is separate from notebook access-code encryption. The implementation below describes today's transfer, not a final transport decision.

## Files and dependencies

```text
SharpNote.Host/
  Mcp/
  Controllers/MediaController.cs
SharpNote.Application/
  Tools/MediaTools.cs
  Media/UploadTicket/CreateMediaUploadTicketCommand.cs
  Media/Abstractions/IMediaUploadTicketService.cs
  Media/UploadMedia/UploadMediaCommandHandler.cs
SharpNote.Infrastructure/Media/HmacMediaUploadTicketService.cs
```

Ticket issuance and file transfer are separate requests. The MCP tool checks [OAuth](../oauth/backend-design.md) or [PAT](../personal-access-tokens/backend-design.md) permissions and the user's rights to the destination. The local tool receives only a short-lived upload ticket. It needs neither the caller's long-lived credentials nor S3 access.

## Ticket fields

`HmacMediaUploadTicketService` signs a stateless payload. The signature is specific to media uploads; there is no separate purpose or issue-time field.

| Fields | Type | Meaning |
| --- | --- | --- |
| TicketId, UserId, NotebookId | uuid | Ticket identity, authorized user and approved destination, bound at issue time |
| Version | text | Payload format (`v1`) |
| Kind | text | Optional restriction to one supported media kind |
| Expiry | Unix seconds | Fixed deadline; no use count or consumed flag |

The ticket authorizes multiple files, not writes to a single S3 object key. It does not create a login session. A successful upload does not rotate or renew it.

## Request A: issue once

```text
Pi → MCP create_media_upload_ticket(notebookId, kind?) → MediaTools: require Write
  → CreateMediaUploadTicketCommandHandler: require an owned notebook outside trash
  → IMediaUploadTicketService: issue ticket with fixed expiry
  → return MediaUploadTicketResponse with transfer instructions, limits and expiry
```

The response includes `uploadUrl`, `method` (`POST`), `ticketHeader` (`X-Upload-Ticket`), `ticket`, `formField` (`file`) and `expiresAtUtc`. Treat the ticket and the `curlExample` containing it as credentials.

## Request B: repeat for each local file

```text
Pi → local curl → POST /api/media/ticket-upload
  → MediaController: X-Upload-Ticket header and multipart/form-data file field
  → validate signature and expiry; reject conflicting notebookId or kind
  → UploadMediaCommandHandler → recheck owner, notebook and limits → R2 and PostgreSQL
  → return 201 with id, kind, url, fileName, contentType, sizeBytes, createdAtUtc
```

The local client reads files from the user's device. The model does not need to receive the bytes. Use the [storage write flow](../storage/backend-design.md) for each file. A file reference does not mean a note has been created.

## Ticket lifetime and related tools

- Accept any number of uploads before expiry, subject to separate size, quota and rate limits. Every successful file receives its own ID and object key.
- A failed upload does not consume the ticket. Success just before expiry does not extend the deadline. A new request after expiry needs a new ticket through MCP.
- Reject invalid or expired tickets and out-of-scope targets before writing to R2.
- `CreateMediaUploadTicketCommandHandler` sets a 15-minute lifetime. Validation does not recheck the issuing OAuth grant or PAT. Revoking it does not cancel an outstanding ticket; the ticket still expires on its original schedule.
- `get_media_quota` is read-only. `delete_media` requires Write and is marked destructive. Neither accepts an upload ticket.
- Supported media kinds are image, audio and subtitle. Markdown belongs in `import_page_markdown`. The [media type rules](../storage/backend-design.md#write-flow-and-orphan-cleanup) reject `.md` filenames regardless of the declared MIME type.
