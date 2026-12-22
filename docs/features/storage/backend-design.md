# File storage — backend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Architecture](../../architecture.md)

## Storage boundary and removals

Only the instance operator manages the private Cloudflare R2 bucket and service credentials. First-party and MCP clients never receive bucket credentials or direct bucket URLs. SharpNote does not issue signed media read URLs.

Remove legacy storage subsystems that conflict with FILE-01 and FILE-02:

- User-supplied S3 configuration (`UserStorageConfig`, `StorageConfigController`, `UserStorageConfigCommands`, `PresignUserUploadCommands`, `UserStorageSecretService`, `S3SecretProtector`, `S3SigV4Presigner`, `UserStorageResponses`, `IUserStorageServices`).
- Personal key vault (`UserVault`, `VaultController`, `VaultCommands`, `VaultContracts`, `UserVaultServices`, `UserVaultRepository`, `UserVaultConfiguration`).
- Server-local disk storage (`LocalFileMediaStorage`, `MediaLocalStorageGate`).
- Self-signed media read URLs (`IMediaUrlSigner`, `HmacMediaUrlSigner`, `SignMediaUrlsCommand`, `POST /api/media/sign`).

Store shared pronunciation audio (`.mp3`) in the same R2 bucket under a dedicated prefix (for example `pronunciations/`). Keep `WordPronunciation.RawPayloadJson` in PostgreSQL: words are deduplicated globally, PostgreSQL TOAST-compresses large text columns, and retaining the payload avoids re-calling the external dictionary API or making extra R2 reads.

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
| `NotebookId` | `uuid?` | FK → `Notebook.Id`; used for notebook read/write authorization |
| `Kind` | `varchar` | Validated media kind (`image`, `audio`, `subtitle`) |
| `StorageKey` | `varchar(512)` | UQ; server-assigned R2 object key |
| `FileName` | `varchar(255)` | Original display filename |
| `ContentType` | `varchar(128)` | Validated MIME type |
| `SizeBytes` | `bigint` | Actual bytes received |
| `Sha256` | `varchar(64)` | Content digest used for `ETag` and integrity |
| `CreatedAtUtc` | `timestamptz` | Registration time |

Remove `StorageProvider` and `ExternalUrl` once all managed media lives in the single instance R2 bucket.

## Quota and abuse protection

Compute quota directly from PostgreSQL without a separate counter table or R2 listing:

- **Per-user limits:** Store `StorageQuotaBytes` (`bigint`, default `1_073_741_824` = 1 GiB) and `MaxFileSizeBytes` (`bigint`, default `20_971_520` = 20 MiB) on `User` so individual accounts can be upgraded later without code changes. Note that single-request uploads proxied through Cloudflare Free/Pro remain bounded by Cloudflare's 100 MB request-body cap.
- **Per-user used bytes:** `SELECT COALESCE(SUM("SizeBytes"), 0) FROM "MediaAssets" WHERE "OwnerUserId" = @userId` (backed by an index on `OwnerUserId`).
- **Instance used bytes:** `SELECT COALESCE(SUM("SizeBytes"), 0) FROM "MediaAssets"` for the global hard cap.

Serialize quota check and insert per user inside a transaction so concurrent uploads cannot exceed the user's quota. Enforce four layers of cost protection (important because Cloudflare R2 itself has no native hard spend cap — only email Budget Alerts):

1. **Upload gates:** Require authenticated owner (or valid upload ticket), validate MIME type, check the user's `MaxFileSizeBytes` and remaining `StorageQuotaBytes`, and enforce the instance-wide storage cap (configured via `MediaOptions`).
2. **Rate limits:** Apply per-user and per-IP rate limits on uploads and reads at the API layer and Cloudflare WAF.
3. **Edge & egress efficiency:** Keep the R2 bucket private. Use Cloudflare R2 ($0 egress) and serve public immutable assets (such as pronunciation audio) through Cloudflare edge caching so cache hits incur zero Class B operations.
4. **Hard circuit breaker:** Reject new writes with `503` when instance-wide daily/monthly upload or storage ceilings are hit. Configure Cloudflare account Budget Alerts as an early warning (informational only; they do not pause R2).

## Delivery and HTTP caching

Serve notebook media through `GET /api/media/{id}` after verifying `MediaAsset.NotebookId` against notebook read access rules (owner, public, shared, or access code; reject trashed notebooks with `404`).

- **Notebook media (`/api/media/{id}`):** Return `ETag: "<sha256>"` and `Cache-Control: private, no-cache`. Handle `If-None-Match` by returning `304 Not Modified` with zero body and zero R2 reads after authorization passes. Never mark potentially private media as `public` so Cloudflare never caches it across users and revoking access takes effect immediately.
- **Pronunciation audio:** Public, immutable, globally shared. Serve with `Cache-Control: public, max-age=31536000, immutable` and `ETag`.

## Write flow and orphan cleanup

```text
UploadMediaCommandHandler → validate auth, type, size, quota
  → allocate Id and StorageKey
  → IMediaStorage → S3MediaStorage → write object to R2
  → PostgreSQL → insert MediaAsset metadata
  → return assetId, url (/api/media/{id}), fileName, contentType, sizeBytes
```

- If permission, validation, or quota fails, do not write to R2.
- If the R2 write fails, return an error and never fall back to local disk.
- If metadata commit fails after the R2 write, immediately attempt best-effort `DeleteObject`.
- Do not build a scheduled orphan-object reconciliation job or real-time block-to-media reference table yet; defer periodic cleanup until storage growth justifies it. Unreferenced assets remain counted against the owner's quota until manually deleted (`DELETE /api/media/{id}`) or removed with their notebook.

## Open questions

- Concrete default values for the instance-wide storage cap and daily/monthly circuit breaker limits.
- Background cleanup mechanism when deleting a notebook permanently with many associated R2 objects.
- Whether individual upgraded accounts exceeding Cloudflare's 100 MB single-request proxy limit should use a separate upload path in the future.
