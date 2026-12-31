# Accounts and sessions — frontend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Backend design](backend-design.md) · [Architecture](../../architecture.md)

**Requirement IDs:** AUTH-01, AUTH-02, AUTH-03, AUTH-07

## Protocol decision

All official clients use the same [JSON API](backend-design.md#http-contracts). The web app at `https://csharp.host` calls `https://api.csharp.host`. Use the access JWT as a Bearer credential for protected requests. Send the refresh token in the JSON body only to the first-party refresh and logout endpoints. Official clients use no web-only endpoints or authentication cookies. OAuth and PATs have separate contracts.

## Files and ownership

```text
clients/web/src/
├── features/{login,register}/       Forms and navigation
└── core/
    ├── api/                         Generated OpenAPI types
    ├── auth/
    │   ├── auth-api.ts
    │   ├── auth-store.ts
    │   ├── session-storage.ts
    │   └── session-manager.ts
    └── http/http-client.ts
```

| File | Owns | Does not own |
| --- | --- | --- |
| `auth-api.ts` | Typed register, login, refresh, logout and profile requests | Storage, retries or UI state |
| `auth-store.ts` | Zustand snapshot for React: status, user and recovery errors | Raw credentials, persistence or refresh decisions |
| `session-storage.ts` | Read, validate, replace and clear a saved session record; report external changes | Network calls, login decisions or navigation |
| `session-manager.ts` | The active session, restore, sign-in, sign-out, rotation and coordination across requests and tabs | Rendering or routing |
| `http-client.ts` | HTTP transport, attaching the Bearer header to trusted API calls and bounded retries | Persisting credentials or performing rotation itself |

See [Code and contracts](../../../AGENTS.md#code-and-contracts) for generated API types. The storage record and UI snapshot are local models, not additional API contracts.

## Dependencies

```text
Forms and route guards → session-manager.ts → auth-api.ts → raw HTTP transport
React views            ← auth-store.ts     ← session-manager.ts
                                             └→ session-storage.ts
Protected request → http-client.ts → injected session callbacks → session-manager.ts
```

Expose raw and authenticated request paths from the HTTP layer. Wire the callbacks at startup rather than importing the manager into the transport. Register, login, refresh and logout must bypass automatic refresh. Otherwise a failed refresh could call itself. The manager alone publishes session changes; components never read browser storage.

## Session ownership (AUTH-02, AUTH-03)

**Decision:** one shared renewal record per web origin and browser storage partition. Each tab owns its access token. Serialize changes to the shared record instead of merging competing copies.

| Location | Fields | Lifetime |
| --- | --- | --- |
| Zustand UI snapshot | `status` (initializing, authenticated, anonymous, unavailable), nullable `user` and `sessionId`, separate recovery error | Current tab |
| Session manager | Server-issued `sessionId`, `accessToken`, `accessTokenExpiresAtUtc`, pending refresh promise | Memory in one tab |
| `localStorage` key `sharpnote.session` | `sessionId`, `refreshToken`, `refreshTokenExpiresAtUtc` | Shared across reloads and tabs |

Use the server's stable `sessionId` for the entire sign-in. Read the refresh token from storage when needed; do not keep a second long-lived copy in each tab. The server identifies the session. The client neither ranks tokens by value or expiry nor persists a revision counter. A tab-local generation counter lets the manager and HTTP client discard late results even if the identity changes and then returns to anonymous.

Scripts on the web origin can read local storage. Never log tokens, place them in URLs, expose them in UI diagnostics or broadcast them as synchronization messages.

`AuthRoute` in `routes.tsx` keys protected content by session ID so a new sign-in resets local UI state. The read-only `/settings/profile` view uses the session profile and loads storage quota separately by user ID.

## One writer at a time

Use a single exclusive Web Lock named `sharpnote.session` for all changes to the shared record: sign-in, registration, account replacement, refresh, logout and conditional cleanup. Keep the storage adapter limited to reading, writing, clearing and reporting changes. The manager owns coordination.

1. Capture the expected session ID (or absence of a session) when starting an operation. After acquiring the lock, read the current record again. If the identity changed, abandon the old operation and reconcile with the current record.
2. For renewal, use only the token read inside the lock. Keep the lock through the API call and replacement of the record. Check that the session and submitted credential still match before replacing or clearing anything. Never overwrite a different sign-in.
3. Update the writing tab directly and release the lock. Other tabs treat a `storage` event as a notification to re-read the record, not as an instruction to copy the event payload. Schedule any follow-up renewal outside the lock.

| Record observed by another tab | Action |
| --- | --- |
| Same session ID, rotated refresh token | Keep this tab's valid access token and user. Do not renew just because another tab did. |
| New session ID | Drop the previous in-memory identity, ignore its pending results and restore the new session. |
| Record removed | Clear local credentials and show the signed-out state. Never write an old record back. |

## Request flows

### Sign in, register or switch accounts

Before sending a login or registration request, acquire the session lock and verify that local storage is readable and writable. If either capability is unavailable, do not submit the form. Release the lock for the [login or registration request](backend-design.md#http-contracts). Before accepting the result, reacquire the lock and check both the saved session ID and the tab's generation against their starting values. If either changed, discard the result and request logout of the newly issued session. Otherwise, persist only the three renewal fields, keep the access token in memory and publish the new user. Return to the intended internal page. Public routes do not require a login redirect.

### Restore and renew on demand

```text
Startup → check Web Locks and local storage
  ├─ unavailable → public browsing only, offer retry
  ├─ missing record → anonymous
  ├─ expired or malformed → conditional cleanup → sign in again
  └─ usable → initializing → coordinated refresh
       ├─ success → replace saved token → authenticated
       ├─ confirmed invalid → clear only matching record → anonymous
       └─ temporary network failure → retain record, offer retry
```

Do not run a background refresh timer. Before a protected request, renew if the tab has no usable access token or it is near expiry. Within a tab, callers for the same session share one pending refresh. Reuse a newer valid access token if another caller already renewed it.

For example, tabs A and B both need access. A takes the lock, exchanges R1 for R2, saves R2 and releases the lock. B then reads R2, not its earlier view of R1. If B still needs an access token, it exchanges R2 for R3. Two **sequential** renewals are acceptable. A keeps its own valid access token.

Treat `401 token_expired` on a protected request as an expiry signal. A `401 invalid_refresh_token` from the refresh call ends only the matching saved session. After `401 token_expired`, replay only `GET`, `HEAD` or `OPTIONS`, at most once under the original session. Never replay across accounts, on permission denial, after an ambiguous write failure or recursively on a refresh request.

### Sign out

Under the same lock, read the matching credential and call `POST /api/auth/logout` through the raw transport. On success, remove only the matching saved record and clear the writing tab. The initiating tab then attempts to clear that user's local drafts and page cache. Other tabs follow the removal. Discard late responses belonging to the old session. Do not report a failed logout as confirmed server revocation.

## Recovery and late responses

| Case | Expected behavior |
| --- | --- |
| Web Locks unavailable or storage inaccessible | Enter `unavailable`, drop in-memory credentials and ignore pending results. Do not infer logout or delete a record because it cannot be read. Block login, registration and protected routes; keep public pages accessible anonymously. Explain the browser requirements. Retry checks both capabilities and restores the current shared record. Never keep a memory-only refresh token. |
| Conflicting or unusable credentials, including a rotation that cannot be saved | Stop using the affected state. Require a new sign-in if there is no reliable current record. Do not erase a newer session. |
| Offline or transient server failure | Preserve the saved record and report a retryable error. Do not infer revocation from a timeout. |
| A late response arrives after logout or account replacement | Ignore it. Do not restore the previous user or retry their request under the new account. |

Renew up to 30 seconds early. If logout fails, report the failure and offer retry. If a newly issued session cannot be saved, do not publish it; request revocation of the discarded refresh token.
