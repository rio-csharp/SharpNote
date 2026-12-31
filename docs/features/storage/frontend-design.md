# File storage — frontend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Backend design](backend-design.md) · [Architecture](../../architecture.md)

## Scope

The web client uses only instance-managed storage. There is no bucket setup, vault unlock or URL signing step. `clients/web/src/features/profile/ProfilePage.tsx` shows used, total and remaining bytes and the effective single-file limit from `GET /api/media/quota`. It shows a loading state and offers retry on failure.

For API changes, follow [Code and contracts](../../../AGENTS.md#code-and-contracts).

## Media API and caching

`clients/web/src/core/media/media-api.ts` exposes:

- `upload(file, kind?, notebookId?)` → `POST /api/media` (`FormData`)
- `quota()` → `GET /api/media/quota` (returns per-user usage)
- `remove(id)` → `DELETE /api/media/{id}`
- `fetchMediaBlob(id, accessCode?, signal?)` → `GET /api/media/{id}` with optional authentication

`clients/web/src/core/media/use-media-url.ts` handles managed URLs:

- Fetch `/api/media/{id}` with the `Authorization` token when available and optional `X-Notebook-Code` header, converting the response to an object URL. Third-party external URLs are passed through directly without fetching.
- Rely on the browser's native HTTP cache (`Cache-Control: private, no-cache` + `ETag` / `304 Not Modified`) rather than building a custom IndexedDB media cache.
- `acquireMediaUrl` shares pending requests and object URLs by session generation, access-code revision (or no code) and media ID. Reusing a blob does not trigger HTTP revalidation. `useMediaAccess` discards stale results when the URL, session or code changes.
- Revoke cached object URLs on session change, sign-out, or eviction to avoid memory leaks.
- `useMediaAccess` marks `401`, `403` and `404` as `restricted` so callers can show a restricted placeholder. Other errors set `failed` instead.
