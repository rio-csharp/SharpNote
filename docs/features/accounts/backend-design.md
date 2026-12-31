# Accounts and sessions — backend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Architecture](../../architecture.md)

**Requirement IDs:** AUTH-01, AUTH-02, AUTH-03, AUTH-07

## Files and dependencies

```text
SharpNote.Host/
  Controllers/AuthController.cs
SharpNote.Application/
  Auth/Register/RegisterCommandHandler.cs
  Auth/Login/LoginCommandHandler.cs
  Auth/RefreshSession/RefreshTokenCommandHandler.cs
  Auth/Logout/LogoutCommandHandler.cs
  Auth/Shared/{AuthSessionIssuer,AuthSessionResponse}.cs
  Sessions/SessionService.cs
  Sessions/Abstractions/ISessionStore.cs
SharpNote.Domain/Identity/{User,UserSession,RefreshToken}.cs
SharpNote.Infrastructure/Auth/{SessionStore,RefreshTokenHasher,JwtAccessTokenGenerator}.cs
```

Auth and [OAuth](../oauth/backend-design.md) share `SessionService` for creation, rotation, expiry, reuse detection and revocation. Each entry point validates its own credentials, sets expiry and reuse policies, and defines token claims, issuer, audience, access rules and error responses. Neither can refresh the other's tokens. First-party login does not depend on OAuth.

## Data model

```text
User
├── UserSession × N
│   ├── RefreshToken × N    one row per generation
│   └── OAuthGrant × 0..1   exactly one for OAuth, none for FirstParty
└── PersonalAccessToken × N independent of sessions
```

| Entity | Fields | Type | Meaning |
| --- | --- | --- | --- |
| User | Id | uuid | PK |
| User | Email, UserName | text | Each unique after normalization; both support login |
| User | DisplayName | text | Display only |
| User | PasswordHash | text | Never returned in profile responses |
| User | CreatedAtUtc | timestamptz | Registration time |
| UserSession | Id | uuid | PK; identifies the sign-in and its refresh token family. No separate FamilyId. |
| UserSession | UserId | uuid | FK → User.Id |
| UserSession | Type | text | Immutable: FirstParty or OAuth |
| UserSession | CreatedAtUtc, ExpiresAtUtc | timestamptz | Start and current expiry |
| UserSession | LastRefreshedAtUtc | timestamptz? | Null until first renewal; not the last note activity |
| UserSession | RevokedAtUtc, RevokedReason | timestamptz?, text? | Set together; e.g. Logout, Replaced, GrantRevoked |
| RefreshToken | Id, SessionId | uuid | PK and FK → UserSession.Id, respectively |
| RefreshToken | TokenHash | text | UQ; no plaintext storage |
| RefreshToken | CreatedAtUtc, ExpiresAtUtc | timestamptz | Validity of this generation only |
| RefreshToken | RevokedAtUtc, RevokedReason | timestamptz?, text? | Set together; distinguish Rotated from termination |

Index sessions by `(UserId, Type, CreatedAtUtc)`. Derive `IsActive` from expiry and revocation rather than storing a flag. A partial unique index on `RefreshToken(SessionId)` where `RevokedAtUtc IS NULL` permits at most one unrevoked generation. Check expiry separately. Neither an expired nor a revoked session can renew, even if its token has not expired.

## Access token validation and web deployment

For first-party and OAuth JWTs, validate the signature, issuer, audience, lifetime and applicable claims locally. Do not query UserSession on every business request. Continue checking resource permissions. Session creation, renewal, logout and management still use persistent state. PAT validation uses the [PAT store](../personal-access-tokens/backend-design.md).

The production web origin is `https://csharp.host`; the API origin is `https://api.csharp.host`. **Decision:** all official clients use the same JSON access-token and refresh-token contract. The web client sends a Bearer access JWT on protected requests and submits the refresh token in JSON for renewal and logout. There is no separate cookie-based web endpoint. Allow the web origin and required headers, including Authorization and Content-Type, in the API CORS policy.

## HTTP contracts

JSON requests and responses. Management requests require a first-party access token. Derive the user and current session from verified `sub` and `sid` claims, not client-supplied account IDs.

| Request | Input | Success |
| --- | --- | --- |
| POST /api/auth/register | email, userName, password, displayName | AuthSessionResponse; reject if registration is closed |
| POST /api/auth/login | identifier, password | AuthSessionResponse |
| POST /api/auth/refresh | refreshToken | AuthSessionResponse with unchanged sessionId |
| POST /api/auth/logout | Current refreshToken | 204; repeated logout does not affect other sessions |
| GET /api/auth/me | First-party identity | id, userName, email, displayName, createdAtUtc |

**Proposed remote session management (AUTH-07):** release scope is pending. These routes are not part of the available API.

| Request | Input | Success |
| --- | --- | --- |
| GET /api/sessions | First-party identity | Items: sessionId, isCurrent, createdAtUtc, lastRefreshedAtUtc, expiresAtUtc |
| DELETE /api/sessions/{sessionId} | Selected session ID | 204; only the caller's first-party session |
| DELETE /api/sessions/others | Current session from verified identity | 204; preserve current session and all OAuth grants |

`AuthSessionResponse`: `user` (profile above), `sessionId: uuid`, `accessToken: string`, `accessTokenExpiresAtUtc: timestamp`, `refreshToken: string`, `refreshTokenExpiresAtUtc: timestamp`.

The `sessionId` in the response must equal the issued access JWT's `sid` and remain stable during rotation. The embedded user profile and `/api/auth/me` both include `createdAtUtc`. Distinguish `401 token_expired` on a protected request from `401 invalid_refresh_token` on renewal. A permission denial is not a signal to renew.

## Sign-in and renewal

```text
Client → POST /api/auth/login → AuthController
  → LoginCommandHandler: look up User and verify password
  → SessionService: create FirstParty session and first refresh token
  → ISessionStore → SessionStore → PostgreSQL: commit
  → AuthSessionResponse → client

Client → POST /api/auth/refresh → AuthController
  → RefreshTokenCommandHandler → SessionService
  → SessionStore: find by TokenHash; check type, session, token and expiry
  → PostgreSQL: rotate and update LastRefreshedAtUtc and ExpiresAtUtc
  → client replaces credentials after commit
```

Use the short-lived access token for business requests. A refresh token is not a business credential. Only a successful sign-in or renewal moves the sliding expiry. Ordinary API calls and failed or repeated requests do not extend it. There is no fixed maximum first-party session age.

Example with a **hypothetical** 30-day window: sign in on day 0, renew on days 20 and 40. Expiry moves from day 30 to 50 to 70. A new renewal request on day 71 requires sign-in.

Rotation and revocation share a PostgreSQL transaction lock keyed by session ID. Rotation looks up the token hash again after acquiring the lock, so it sees any intervening rotation or logout. Mark the old generation as rotated, insert its successor and update the session together in one transaction. Reusing an old token never returns another token, even within a retry grace period. If policy requires revocation, commit it even when the renewal request fails.

## Sign out on the web while the phone stays signed in

User U has a phone session M and a web session W. The user explicitly clicks **Sign out** on the web.

```mermaid
sequenceDiagram
    participant Web as Desktop browser
    participant API as AuthController
    participant S as SessionService
    participant DB as PostgreSQL
    participant App as Phone
    Web->>API: POST /api/auth/logout (web refresh token)
    API->>S: LogoutCommandHandler requests sign-out
    S->>DB: Find W by token hash and check FirstParty type
    S->>DB: End W and its active refresh token together
    DB-->>S: Commit, leaving M unchanged
    S-->>API: Done
    API-->>Web: 204; clear web sign-in state
    App->>API: POST /api/auth/refresh (phone refresh token)
    API->>S: Renew M
    S->>DB: Rotate M's token and update expiry
    DB-->>S: Commit
    S-->>API: New credentials for M
    API-->>App: 200; no new sign-in needed
```

Scope the write to W, not all sessions of U. Set W's `RevokedAtUtc` and `RevokedReason = Logout`; invalidate its active refresh token. M changes only on its own renewal. Coordinate logout and renewal per session so rotation cannot undo a committed logout. Stopping renewal does not by itself invalidate outstanding access tokens.

## Renewal guarantees and open questions

- Concurrent renewals with one token produce at most one successor. A token submitted to the wrong session type cannot convert or revoke the session.
- For an otherwise valid rotated token, the current first-party policy rejects reuse within 30 seconds of rotation without ending the session. Later reuse revokes the session. OAuth has no grace period. Neither policy restores a revoked or replaced session.
- `RefreshTokenCleanupService` deletes expired token generations in batches. Expiry checks do not depend on cleanup.
- **Open:** first-party sliding window and JWT lifetime, retry grace and reuse policy by session type, and device display fields. The OAuth access-token lifetime is fixed in the [OAuth design](../oauth/backend-design.md).
- **Deferred:** account management extensions, password changes, retention and cleanup policies.
