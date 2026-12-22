# MCP file uploads — backend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Architecture](../../architecture.md)

**Proposed design:** FILE-03, FILE-04

**Review scope:** Keep temporary MCP upload tickets. They authorize uploads only, not media reads. Ticket protection is independent of notebook access-code encryption. File layouts, fields and transfer details below are proposals for a later feature review.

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
SharpNote.Infrastructure/Media/MediaUploadTicketService.cs
```

Ticket issuance and file transfer are separate requests. The MCP tool checks [OAuth](../oauth/backend-design.md) or [PAT](../personal-access-tokens/backend-design.md) permissions and the user's rights to the destination. The local tool receives only a short-lived upload ticket. It needs neither the caller's long-lived credentials nor S3 access.

## Ticket fields

Target: one required notebook per ticket (`notebookId` is required on `create_media_upload_ticket` so every uploaded asset has explicit notebook authorization). These are logical fields carried in a stateless HMAC-signed ticket; no database table is required.

| Fields | Type | Meaning |
| --- | --- | --- |
| TicketId, UserId, NotebookId | uuid | Ticket identity, authorized user and approved destination, bound at issue time |
| Purpose | text | Upload only; no read, deletion or storage management |
| IssuedAtUtc, ExpiresAtUtc | timestamptz | Fixed lifetime; no use count or consumed flag |

The ticket authorizes multiple files, not writes to a single S3 object key. It does not create a login session. A successful upload does not rotate or renew it.

## Request A: issue once

```text
Pi → MCP create_media_upload_ticket(notebookId) → MediaTools.cs
  → CreateMediaUploadTicketCommand: check caller scope and notebook write access
  → IMediaUploadTicketService: issue ticket with fixed expiry
  → return uploadUrl, method, ticket, expiresAtUtc, formField
```

Reject read-only callers. The proposed response uses `method = POST` and `formField = file`. The upload address is reusable until the ticket expires.

## Request B: repeat for each local file

```text
Pi → local curl → POST /api/media/ticket-upload
  → MediaController: X-Upload-Ticket header and multipart/form-data file field
  → verify ticket purpose, expiry, target and file limits
  → UploadMediaCommandHandler → S3 object and PostgreSQL metadata
  → return assetId, fileName, contentType, sizeBytes
```

The local client reads files from the user's device. The model does not need to receive the bytes. Use the [storage write flow](../storage/backend-design.md) for each file. A file reference does not mean a note has been created.

## Technical checks and open questions

- Accept any number of uploads before expiry, subject to separate size, quota and rate limits. Every successful file receives its own ID and object key.
- A failed upload does not consume the ticket. Success just before expiry does not extend the deadline. A new request after expiry needs a new ticket through MCP.
- Reject invalid or expired tickets and out-of-scope targets before writing to R2.
- Use a fixed 15-minute lifetime with stateless HMAC signing (`HmacMediaUploadTicketService`), isolated from notebook access-code encryption keys.
- Revoking the originating OAuth grant or PAT does not maintain a ticket revocation table; any outstanding ticket expires naturally within its remaining 15-minute window (matching the 15-minute OAuth JWT boundary).
- Update `MediaTools.CreateMediaUploadTicket` description and contract to reflect reusable (not single-use) tickets with required `notebookId`. Retain `get_media_quota` and `delete_media` (Write scope, destructive hint).
- Allow only image, audio, and subtitle files validated by `MediaFileRules`; reject `.md` uploads (use `import_page_markdown` instead).
