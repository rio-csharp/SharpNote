# OAuth app access — backend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Architecture](../../architecture.md)

**Requirement IDs:** AUTH-04, AUTH-05, AUTH-07

## Files and dependencies

```text
SharpNote.Host/Controllers/{OAuthController,OAuthManagementController}.cs
SharpNote.Application/OAuth/
  RegisterClient/RegisterOAuthClientCommandHandler.cs
  Revoke/RevokeOAuthTokenCommandHandler.cs
  OAuthScopeCatalog.cs
  Authorize/{PrepareOAuthAuthorizationQueryHandler,ApproveOAuthAuthorizationCommandHandler}.cs
  Authorize/OAuthAuthorizationValidator.cs
  Token/ExchangeOAuthTokenCommandHandler.cs
  Grants/{ListOAuthGrantsQueryHandler,RevokeOAuthGrantCommandHandler}.cs
SharpNote.Domain/Identity/{OAuthClient,OAuthAuthorizationCode,OAuthGrant}.cs
SharpNote.Infrastructure/
  OAuth/{OAuthClientMetadataResolver,OAuthTokenGenerator,OAuthOptions}.cs
  Persistence/{OAuthClientStore,OAuthAuthorizationCodeStore,OAuthGrantStore}.cs
```

OAuth 2.1 lets MCP clients such as Gemini use browser consent. OAuth handlers validate the client, resource and approved scope. They depend on the [shared session service](../accounts/backend-design.md) for rotation and termination, but use separate credentials, token claims, expiry settings and error responses. OAuth stores and session stores must join the same database transaction during replacement.

## Client identification and scopes

Support two client identification paths. Advertise the registration endpoint and CIMD support in the authorization server metadata.

| Path | Handling |
| --- | --- |
| Dynamic Client Registration (DCR) | `POST /oauth/register` issues a client ID and stores the registered client and redirect URIs in OAuthClient. A new registration can produce a different ID. |
| Client ID Metadata Document (CIMD) | Resolve and validate the metadata document for a URL-based client ID. Use the verified ID and validated redirect URIs for authorization. |

CIMD requires an HTTPS URL with a non-root path, no user information or fragment, and a public network destination. The document's `client_id` must match the URL exactly. Callback matching is exact except for the loopback port on native CIMD clients or those with no application type and `token_endpoint_auth_method=none`.

Both paths use the same consent, grant replacement and renewal rules. Never merge registrations by display name.

| Selected tier | Effective scopes |
| --- | --- |
| Read | `mcp:read` |
| Write | `mcp:read mcp:write` |
| Manage | `mcp:read mcp:write mcp:manage` |

If the client omits scope, all three tiers are available for consent. If the client specifies scopes, offer only the highest requested tier and the tiers below it. Reject unknown scopes. The initial UI selection is Read. Require an explicit valid selection on approval. Validate it against the normalized request on the server. Reject an unknown or excessive selection. Resource permissions still apply.

## Data model

| Entity | Fields | Type | Meaning |
| --- | --- | --- | --- |
| OAuthClient | Id | uuid | Internal primary key |
| OAuthClient | ClientId, ClientName | text | Unique local registration identifier and display name |
| OAuthClient | RedirectUrisJson | text | JSON array of registered callback addresses |
| OAuthClient | CreatedAtUtc | timestamptz | Registration time |
| OAuthAuthorizationCode | Id, UserId | uuid | PK and FK → User.Id |
| OAuthAuthorizationCode | CodeHash | text | UQ; one successful exchange |
| OAuthAuthorizationCode | ClientId, ClientName, RedirectUri | text | Approved app and callback |
| OAuthAuthorizationCode | Scope, Resource, CodeChallenge | text | Approved rights, target and PKCE challenge |
| OAuthAuthorizationCode | CreatedAtUtc, ExpiresAtUtc | timestamptz | Issue and expiry times |
| OAuthAuthorizationCode | ConsumedAtUtc | timestamptz? | Set upon successful exchange |
| OAuthGrant | SessionId | uuid | PK and FK → UserSession.Id; OAuth only |
| OAuthGrant | ClientId, ClientName | text | Verified identity and display snapshot |
| OAuthGrant | Scope, Resource | text | Read during renewal, not copied into each token generation |

**Grant identity:** use `(UserId, ClientId)` with the verified client ID. Neither a display name change nor different scope or resource values justify a parallel active grant. Index `OAuthGrant(ClientId, SessionId)` for lookup. This index alone cannot enforce one active grant per user and app because ownership lives on the session.

## Browser flow and request contracts

```text
MCP client → GET /oauth/authorize → OAuthController → web /connect/authorize
  → consent page → OAuthManagementController: load app, resource and permissions
  → user approves → POST /api/oauth/authorize/approve → ApproveOAuthAuthorizationCommandHandler
  → store OAuthAuthorizationCode → validated callback with code and state
MCP client → POST /oauth/token → OAuthController → ExchangeOAuthTokenCommandHandler
  → check code, client, callback, resource and PKCE
  → transaction: consume code, replace old grant, create session, grant and refresh token
  → return credentials after commit
```

| Request | Main inputs | Result |
| --- | --- | --- |
| POST /oauth/register | redirect_uris, client_name?, grant_types?, response_types?, token_endpoint_auth_method? | client_id, client_id_issued_at, client_name, redirect_uris, grant_types, response_types, token_endpoint_auth_method |
| GET /oauth/authorize | response_type=code, client_id, redirect_uri, scope, resource, state, code_challenge, code_challenge_method | Browser consent; no code on cancellation |
| GET /api/oauth/authorize/context | First-party identity and authorization parameters | clientId, clientName, redirectUri, scopes (array), resource, state, hasActiveGrant (boolean for this user and client ID) |
| POST /api/oauth/authorize/approve | First-party identity, authorization parameters, approve, approvedScope on approval | Return `{ redirectUrl }` for approval or denial; no grant replacement here |
| POST /oauth/token (exchange) | grant_type=authorization_code, code, client_id, redirect_uri, code_verifier, resource | Token response |
| POST /oauth/token (renewal) | grant_type=refresh_token, refresh_token, client_id, resource | Validate binding, rotate within the existing session, return token response |
| POST /oauth/revoke | Form field `token` (OAuth refresh token) | End the matching OAuth session if found. Return 200 for an unknown token as well. |
| GET /api/oauth/grants | First-party access token | Active items only: sessionId, clientId, clientName, scopes (array), resource, createdAtUtc, expiresAtUtc |
| DELETE /api/oauth/grants/{sessionId} | First-party access token and selected session ID | Check owner and OAuth type, terminate only that session, return 204 |

Publish metadata at `/.well-known/oauth-protected-resource`, `/.well-known/oauth-protected-resource/mcp` and `/.well-known/oauth-authorization-server`. Public clients use PKCE S256 and `token_endpoint_auth_method=none`. Validate the callback and target resource. An omitted resource, the API base URL and the MCP resource URL resolve to the canonical MCP resource. Reject other resource values.

The consent context and grant list use `scopes: string[]`. For approval use a single `approvedScope` such as `mcp:write`, then expand it on the server. For denial use `approve: false` and no selected tier. Preserve the original request parameters and revalidate them. Each active grant is identified by `sessionId`.

Token requests use form fields. The response contains `access_token`, `token_type`, `expires_in`, `refresh_token` and `scope`. The [required lifetime](requirements.md) is **15 minutes** (`expires_in = 900` seconds) on both initial issuance and renewal. Refresh tokens and authorization codes have independent lifetimes. Renewal never expands scope or creates another grant.

List only unexpired, non-revoked OAuth sessions belonging to the caller. Exclude replaced sessions. Do not expose a history list or history-deletion endpoint. This does not require physically deleting historical rows.

### Open contract questions

- Is 15 minutes a fixed product limit or the deployment default? `OAuth:AccessTokenLifetimeMinutes` defaults to 15 but accepts 1–1,440 minutes.
- Must renewal requests include `client_id`? The exchange requires it, while renewal checks it against the existing grant only when supplied.

## Grant replacement and renewal

**Replacement rule:** the last successfully committed authorization code exchange for the same user and verified client ID wins. Consume the code, terminate the previous grant and create its replacement in one transaction. Merely opening consent, approving without exchange, code expiry or a rolled-back exchange leaves the original grant intact.

- A conditional update consumes each code at most once. A PostgreSQL transaction lock on `(UserId, ClientId)` serializes exchanges even before the first grant exists. Replacement then locks each previous session before revoking it, so renewal cannot undo replacement.
- Replacing read/write with read-only must stop the old session from renewing, even if its history remains. Do not affect other users, apps, PATs or official clients.
- Validate access JWTs without per-request session lookups, as described in the [shared session design](../accounts/backend-design.md). A previous token may carry the old scopes until expiry. Only renewal stops immediately.
- DCR and CIMD use the same replacement key. The [shared session policy](../accounts/backend-design.md#renewal-guarantees-and-open-questions) currently revokes an OAuth session on reuse of an otherwise valid rotated refresh token.
- **Open:** refresh-token lifetime and reuse policy. Internal data retention is deferred.
