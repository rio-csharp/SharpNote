# File storage — requirements

[Feature guide](../../README.md) · [Frontend design](frontend-design.md) · [Backend design](backend-design.md)

## Requirements

| ID | Expected behavior |
| --- | --- |
| FILE-01 | The operator provides a single Cloudflare R2 (S3-compatible) bucket for the entire instance, including user media and shared pronunciation audio. Users do not supply buckets, configure storage credentials, or unlock a personal key vault. The server may stage an upload temporarily for validation and transfer, but local disk is never a permanent store or a fallback. Temporary files must be cleaned up after success, failure or cancellation. |
| FILE-02 | Sharing storage never grants access to another user's files. File access follows the owning notebook's read rules (owner, public, shared, or access code) and rejects trashed notebooks and missing permissions. |
| FILE-03 | Every user has a per-user storage quota (default 1 GiB) and maximum single-file upload size (default 20 MiB) stored in the database so individual accounts can be upgraded later. Uploads exceeding either limit, the instance-wide hard cap, or the proxy request limit are rejected without persisting the file. Users can view their current usage, total quota, and single-file limit on their profile page. |
| FILE-04 | Uploads and reads are protected against runaway billing through authenticated/ticketed uploads, per-user and per-IP rate limits, instance-wide hard limits, and proper HTTP caching so unchanged files are not repeatedly fetched from object storage. |
| FILE-05 | Failed uploads attempt immediate cleanup of any written object. Deleting a file removes both its metadata and object. Files unreferenced from note text remain under the user's quota until manually deleted or deleted with their notebook; no real-time block reference counting or scheduled orphan scan is required yet. |

## Acceptance scenarios

These are target outcomes. The [backend design](backend-design.md) distinguishes current rate limits from these requirements.

- Upload a permitted image or audio file without configuring personal storage; the returned reference uses `/api/media/{id}`.
- Publish a notebook; unrelated private files remain inaccessible. Access to `/api/media/{id}` fails with `404` when unauthorized, revoked, or after a notebook moves to trash.
- When R2 is unavailable, the upload fails rather than falling back to local storage. No media record is created, and temporary staging files are cleaned up.
- Upload fails when the file exceeds the user's single-file limit, remaining quota, or the instance-wide cap.
- Open the profile page and see used storage, total quota, and single-file upload limit.
- Re-opening an authorized media file returns `304 Not Modified` from browser cache revalidation without re-reading R2; switching accounts or revoking access immediately returns `404`.
- Notebook write permission does not allow a user or MCP client to change instance storage settings.
- Pronunciation audio resolves from R2 and is served with immutable caching; its dictionary JSON payload remains stored in PostgreSQL.
