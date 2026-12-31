# OAuth app access — frontend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Backend design](backend-design.md) · [Architecture](../../architecture.md)

**Requirement IDs:** AUTH-04, AUTH-05, AUTH-07

## Scope and files

**Scope: browser consent and grant management.** The MCP client, not the SharpNote web UI, exchanges the authorization code for OAuth tokens.

| Path under `clients/web/src/` | Responsibility |
| --- | --- |
| `features/oauth/OAuthAuthorizePage.tsx` | Consent, replacement warning and approve/cancel actions at /connect/authorize |
| `features/oauth/ConnectedApps.tsx` | Own the active-grant query and revoke mutation; mount beside [PersonalAccessTokens](../personal-access-tokens/frontend-design.md) in IntegrationsPage at /settings/tokens |
| `core/oauth/oauth-api.ts` | Load consent context, submit approval, list and revoke grants |
| `core/permissions/mcp-permissions.ts` | Share the Read default and tier labels with PATs; convert between lower-case tiers and MCP scopes |
| `core/auth/` | Reuse the [first-party session](../accounts/frontend-design.md); do not create a second web login |

## Request flow

`OAuthAuthorizePage` keys both the consent context and the tier selection by user ID and the full authorization query. A selection from a different account or request cannot raise the default tier. `ConnectedApps` keys the grant list by user ID alone.

1. Open the consent page from the [authorization endpoint](backend-design.md). Restore the first-party session or ask the user to sign in before consent.
2. Load `GET /api/oauth/authorize/context` for either DCR or CIMD. Display the app name, destination and requested resource. Use the returned `scopes` to limit the choices. Preselect Read for each new request; Write and Manage require explicit selection. Never auto-approve. Disable approval if there is no valid tier.
3. Use the `hasActiveGrant` field from the server rather than comparing display names. Warn that completing this connection replaces the existing one without merging permissions. Cancelling leaves the previous grant unchanged.
4. Submit the decision to `POST /api/oauth/authorize/approve`. Set `approvedScope` to a single selected MCP scope (for example, `mcp:read`) on approval, or null on denial. Follow the returned `redirectUrl`. Do not treat the click as proof that the app completed the exchange.

## Connected apps

- Load only active connections from `GET /api/oauth/grants`. Display `clientName`, `resource`, the highest tier in `scopes` and `createdAtUtc`. Distinguish same-name apps by `clientId`; target the selected session by `sessionId`.
- Revoke via `DELETE /api/oauth/grants/{sessionId}`. Refresh the list on success. Do not render revoked, expired or replaced grants, a history view or a delete-history action.
- Explain that renewal stops immediately, but an issued access token may work until its original 15-minute lifetime ends. Do not start a new 15-minute countdown at revocation.

## Boundaries

Management uses [generated API types](../../../AGENTS.md#code-and-contracts) and first-party authorization. Do not store the external app's tokens in the web session. Keep queries and pending consent bound to the current account. If it changes, reload consent before approving. Do not show stale grants, and do not mark a failed revocation as successful. Each section owns its query and mutation state.
