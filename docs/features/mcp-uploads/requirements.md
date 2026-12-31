# MCP file uploads — requirements

[Feature guide](../../README.md) · [Frontend design](frontend-design.md) · [Backend design](backend-design.md)

**Product draft:** FILE-03, FILE-04

## User needs

| ID | Expected behavior |
| --- | --- |
| FILE-03 | Ask an MCP client with local file access, such as Pi, to upload files from the user's device. It can use an HTTP tool such as `curl` without sending file contents through the model or giving the tool its PAT or OAuth token. Each successful upload returns a distinct file reference. |
| FILE-04 | Request one short-lived ticket for any number of uploads to the approved target. Success and failure neither consume the ticket nor extend its expiry. Request a new ticket after it expires. |

"Local" means the user's device, not the SharpNote server. A ticket only permits uploads. It does not allow reads, deletion or storage administration. Unlimited uploads per ticket do not remove independent file size, storage quota or request rate limits.

## Acceptance scenarios

- With supported image, audio, or subtitle formats, Pi uploads several files to the specified notebook using the same unexpired ticket. Each file has its own reference. No file overwrites another.
- One upload fails. The next file can still use the same unexpired ticket.
- Upload just before expiry, then start another request after expiry. The second request requires a new ticket.
- Reject ticket requests from a read-only client, requests without a target notebook, and uploads outside the approved target.
- Apply the [storage failure rules](../storage/requirements.md) to each file independently.

## Supported formats

Upload tickets accept only image, audio, and subtitle files as defined by [the storage rules](../storage/backend-design.md). Markdown and text note content are imported directly through `import_page_markdown` rather than uploaded as files through R2. A successful upload stores a media file and returns its `id` and `url` (`/api/media/{id}`); it does not create a page.
