# Personal access tokens — backend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Architecture](../../architecture.md)

**Requirement IDs:** AUTH-06, AUTH-07

## Files and dependencies

```text
SharpNote.Host/
  Controllers/PersonalAccessTokensController.cs
  Hosting/AuthenticationExtensions.cs
SharpNote.Application/PersonalAccessTokens/
  CreatePersonalAccessToken/
  ListPersonalAccessTokens/
  RevokePersonalAccessToken/
SharpNote.Domain/Identity/PersonalAccessToken.cs
SharpNote.Infrastructure/Auth/
  PersonalAccessTokenAuthenticator.cs
  PersonalAccessTokenHasher.cs
```

All three management endpoints require the owner's first-party access JWT. A PAT, even with Manage, cannot manage tokens. Permit PAT authentication only for MCP and the [explicit media exceptions](../../architecture.md#access-boundaries). Runtime validation uses the PAT store and target access rules, not `SessionService`. No session, refresh token or OAuth grant is created for a PAT.

## PersonalAccessToken fields

| Fields | Type | Meaning |
| --- | --- | --- |
| Id, UserId | uuid | PK and FK → User.Id |
| Name, TokenPrefix | text | User label (up to 100 characters) and safe list prefix (up to 24) |
| Scope | text | One tier: `read`, `write` or `manage`; default `read` |
| TokenHash | text | UQ; do not persist plaintext |
| CreatedAtUtc | timestamptz | Issue time |
| ExpiresAtUtc, LastUsedAtUtc | timestamptz? | Null means no expiry or no recorded use, respectively |

There is no PAT revocation timestamp. A token is active if its row exists and `ExpiresAtUtc` is null or strictly later than the current UTC time. Use this predicate for authentication, listing and counting. Expiry makes a token inactive without requiring a cleanup job.

## Request flow

```text
Settings → PersonalAccessTokensController → create/list/revoke use case
  → PAT store scoped to the verified user's ID → PostgreSQL
Pi → MCP authentication → PersonalAccessTokenAuthenticator
  → look up token hash, require an active row and check scope
  → check target permissions → execute permitted tool
```

| Request | Input | Result |
| --- | --- | --- |
| POST /api/tokens | name, scope?, expiresAtUtc? | 200: `{ token, plaintextToken }`; token is the metadata item below |
| GET /api/tokens | Owner's first-party identity | 200: array of the owner's active metadata items only |
| DELETE /api/tokens/{tokenId} | Owner's first-party identity and tokenId | Physically delete the matching row; 204 on success, 404 if absent or not owned |

Metadata: `id`, `name`, `tokenPrefix`, `scope`, `createdAtUtc`, `expiresAtUtc`, `lastUsedAtUtc`. Only the creation response includes `plaintextToken`. Revoked PATs have no stored row or response metadata.

- Default an omitted scope to Read. Reject unknown levels. Expand the selected tier using the same permission order as [OAuth](../oauth/backend-design.md#client-identification-and-scopes).
- The web form sends a UTC deadline for a preset or explicit null for no expiry. A supplied deadline must be in the future. The **form** defaults to 90 days. An omitted or null API deadline means no expiry.
- Allow at most 50 active PATs per user. Reject creation at the limit with 409. Check the count and insert consistently under concurrent creates.
- On successful authentication, update `LastUsedAtUtc` at most once per five minutes per token. Update only an existing row. An in-flight usage update cannot recreate a deleted PAT.
- Do not add edit, renewal, history or reveal endpoints.

## Technical checks

- Never include the token or hash in list responses. Check ownership before revocation.
- After revocation, reject that token on the next call. Other tokens and sessions remain valid.
- A read-only PAT cannot create an [upload ticket](../mcp-uploads/backend-design.md).
- Verify expiry at the exact deadline, exclusion of expired rows from the limit, throttled last-use writes and deletion scoped to the owner. Confirm even a Manage PAT cannot call ordinary notebook REST endpoints.
