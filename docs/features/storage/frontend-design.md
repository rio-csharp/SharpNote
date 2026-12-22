# File storage — frontend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Backend design](backend-design.md) · [Architecture](../../architecture.md)

## Scope and removals

The web client uses only the instance-managed storage endpoints. Remove legacy storage UI and client modules:

- Remove `clients/web/src/core/vault/vault-api.ts`.
- Replace user S3 configuration and vault unlock/management sections in `clients/web/src/features/profile/ProfilePage.tsx` with a read-only storage usage summary displaying used bytes, total quota, remaining quota, and max single-file upload size from `GET /api/media/quota`.
- Remove `customStorageCache`, `isCustomStorageEnabled`, `getStorageConfig`, `updateStorageConfig`, `deleteStorageConfig`, `/api/media/presign` + PUT + `/api/media/complete`, `signUrls` (`/api/media/sign`), and `signedUrlCache` from `clients/web/src/core/media/media-api.ts`.
- Regenerate `@core/api` via `npm run api:types` after removing the backend endpoints.

## Media API and caching

Keep `clients/web/src/core/media/media-api.ts` minimal:

- `upload(file, kind?, notebookId?)` → `POST /api/media` (`FormData`)
- `quota()` → `GET /api/media/quota` (returns per-user usage)
- `remove(id)` → `DELETE /api/media/{id}`
- `fetchMediaBlob(id, accessCode?, signal?)` → authenticated `GET /api/media/{id}`

Update `clients/web/src/core/media/use-media-url.ts`:

- Fetch `/api/media/{id}` with the current `Authorization` token and optional `X-Notebook-Code` header, converting the response to an object URL. Third-party external URLs are passed through directly without fetching.
- Rely on the browser's native HTTP cache (`Cache-Control: private, no-cache` + `ETag` / `304 Not Modified`) rather than building a custom IndexedDB media cache.
- Deduplicate and reuse in-memory object URLs keyed by `sessionGeneration`, `accessCodeRevision`, and `mediaId`. Always include `sessionGeneration` in the hook's resolved state so switching accounts or signing out never flashes or retains the previous user's media URL.
- Revoke cached object URLs on session change, sign-out, or eviction to avoid memory leaks.
- When a media fetch returns `404` or fails authorization, render a restricted placeholder without reporting success.
