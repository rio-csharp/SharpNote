# File storage — backend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Architecture](../../architecture.md)

## Storage boundary

Only the instance operator manages the private Cloudflare R2 bucket and service credentials. First-party and MCP clients never receive bucket credentials or direct bucket URLs. SharpNote does not issue signed media read URLs.

There is no per-user bucket, key vault, presigned upload or local storage fallback.

[Pronunciation audio](../pronunciations/backend-design.md) shares the bucket, not the per-user quota. PostgreSQL keeps the dictionary payload so repeated metadata lookups need neither an external request nor an R2 read.

## Files and dependencies

```text
SharpNote.Application/Media/
  UploadMedia/UploadMediaCommand.cs
  GetMediaContent/GetMediaContentQuery.cs
  GetMediaQuota/GetMediaQuotaQuery.cs
  DeleteMedia/DeleteMediaCommand.cs
  Abstractions/IMediaStorage.cs
  Abstractions/IMediaAssetRepository.cs
  Abstractions/IMediaUploadTicketService.cs
SharpNote.Domain/Media/MediaAsset.cs
SharpNote.Infrastructure/
  Media/S3MediaStorage.cs
  Media/HmacMediaUploadTicketService.cs
  Persistence/SharpNoteDbContext.cs
  Persistence/Configurations/MediaAssetConfiguration.cs
```

## MediaAsset fields

| Field | Storage | Meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK; referenced externally as `/api/media/{id}` |
| `OwnerUserId` | `uuid` | FK → `User.Id`; indexed for per-user quota sums |
| `NotebookId` | `uuid?` | Indexed notebook ID, not a database FK; null means owner-only access |
| `Kind` | `varchar(16)` | Enum name; API values (`image`, `audio`, `subtitle`) |
| `StorageKey` | `varchar(512)` | UQ; server-assigned R2 object key |
| `FileName` | `varchar(255)` | Sanitized display filename |
| `ContentType` | `varchar(128)` | Normalized MIME type |
| `SizeBytes` | `bigint` | Actual bytes received |
| `Sha256` | `varchar(64)` | Content digest used for `ETag` and integrity |
| `CreatedAtUtc` | `timestamptz` | Registration time |

`StorageKey` identifies the object within the instance bucket. Clients receive a media URL, not the key.

## Quota and abuse protection

Compute quota directly from PostgreSQL without a separate counter table or R2 listing:

- **Per-user limits:** Store `StorageQuotaBytes` (`bigint`, default `1_073_741_824` = 1 GiB) and `MaxFileSizeBytes` (`bigint`, default `20_971_520` = 20 MiB) on `User` so individual accounts can be upgraded later without code changes. Proxy request limits still apply.
- **Per-user used bytes:** `SELECT COALESCE(SUM("SizeBytes"), 0) FROM "MediaAssets" WHERE "OwnerUserId" = @userId` (backed by an index on `OwnerUserId`).
- **Instance used bytes:** `SELECT COALESCE(SUM("SizeBytes"), 0) FROM "MediaAssets"` for the global hard cap.

`MediaOptions.MaxFileSizeBytes` also caps each file. `MaxTotalStorageBytes` limits registered media across users. A positive `DailyUploadLimitBytes` counts assets still registered since UTC midnight, not cumulative traffic. Exceeding either instance storage limit returns `503`. These sums exclude shared pronunciation audio and objects awaiting deletion.

The Host limits both upload routes by authenticated user ID or, if absent, IP. This does not by itself meet FILE-04's combined user and IP limits for uploads and reads.

**Proposed controls:** Supplement API limits with Cloudflare WAF rules and add a monthly write cutoff. Budget alerts would warn operators, not stop writes.

## Delivery and HTTP caching

`MediaAccessEvaluator` permits only the asset owner to read unbound media. For notebook media, serve through `GET /api/media/{id}` after verifying `MediaAsset.NotebookId` against notebook read access rules (owner, public, shared, or access code; reject trashed notebooks with `404`).

When deployed, `deploy/media-worker` calls the Host's worker-only `GET /api/media/{id}/authorize` before streaming notebook media from R2. A matching validator can end the request there. Direct Host reads use the same access check.

- **Notebook media (`/api/media/{id}`):** Return `ETag: "<sha256>"` and `Cache-Control: private, no-cache`. Handle `If-None-Match` by returning `304 Not Modified` with zero body and zero R2 reads after authorization passes. Never mark potentially private media as `public` so Cloudflare never caches it across users and each new HTTP request checks current access. This does not invalidate blobs already loaded by the client.
- **Pronunciation audio:** Public, immutable, globally shared. The media worker caches public audio at the edge. Serve with `Cache-Control: public, max-age=31536000, immutable` and `ETag`.

## Write flow and orphan cleanup

```text
UploadMediaCommandHandler → check owner, optional notebook, declared size and media kind
  → stage to a temporary file, count bytes, compute SHA-256 and precheck limits
  → allocate Id and StorageKey
  → IMediaStorage → S3MediaStorage → write object to R2
  → PostgreSQL transaction → lock and recheck the notebook if present
  → acquire the instance quota lock, lock the owner, recheck limits and insert MediaAsset
  → return id, kind, url (/api/media/{id}), fileName, contentType, sizeBytes, createdAtUtc
```

- `MediaFileRules` rejects `.md` filenames regardless of case. For other files it resolves the type by extension, falling back to the supplied MIME type. It does not inspect the file contents.
- Failed prechecks prevent an R2 write. A failed R2 request returns an error without a local fallback. The handler attempts to remove the temporary file in `finally`.
- After an R2 write, a rejected recheck or confirmed rollback permits immediate cleanup. A lost commit acknowledgment is different: the metadata may already exist. The current exception handler attempts deletion even in this case, risking a broken reference. An uncertain outcome requires checking the committed record before deleting the object.
- Removing a reference from note text does not free quota. Owner deletion (`DELETE /api/media/{id}`) and permanent notebook deletion remove metadata and enqueue object keys in the same database save. `PendingMediaDeletionWorker` retries failed R2 deletions with backoff. This queue does not scan for orphan objects or track block references.

## Open questions

- Which layer enforces the combined user and IP limits in FILE-04 for reads and uploads?
- Should revocation affect only future requests or also [blobs already held by an open client](frontend-design.md)?

- Which instance storage and daily/monthly limits should operators adopt? The current `MediaOptions` defaults (100 GiB total, daily limit disabled) do not settle this policy.
- How should background cleanup scale for permanent deletion of notebooks with many objects?
- Whether individual upgraded accounts exceeding the proxy's single-request limit (for example, 100 MB) should use a separate upload path in the future.
