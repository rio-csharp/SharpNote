# Search — Frontend design

See [requirements](requirements.md) and [backend contracts](backend-design.md). Use generated API types from `@core/api` (`SearchNoteHitResponse`, `SearchNotesResponse`).

## Client responsibilities

| File | Responsibility |
| --- | --- |
| `clients/web/src/core/search/search-api.ts` | Call `GET /api/search` with `auth: 'optional'` when `notebookId` is provided (passing `X-Notebook-Code` when present) and `auth: 'required'` for global search. |
| `clients/web/src/core/search/SearchModal.tsx` | Trigger debounced searches, cancel stale requests via `AbortSignal`, allow switching between current-notebook and global scope, and navigate directly to the matched page (and block when present). |
| `clients/web/src/core/search/SearchHitParts.tsx` | Render notebook/page context and highlighted snippet returned by the server. |
| `clients/web/src/core/query/notebook-cache.ts` | Invalidate both notebook-scoped (`['notes-search', notebookId]`) and global (`['notes-search', null]`) search caches after page content saves, imports, and AI workspace mutations. |
