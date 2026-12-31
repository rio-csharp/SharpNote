# Personal access tokens — frontend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Backend design](backend-design.md) · [Architecture](../../architecture.md)

**Requirement IDs:** AUTH-06, AUTH-07

## Scope and files

Use the [official sign-in](../accounts/frontend-design.md) for management, never the PAT being managed. The protected `/settings/tokens` route hosts the integrations page. The page composes two independent sections without a separate global store.

```text
clients/web/src/
├── features/settings/IntegrationsPage.tsx
├── features/oauth/ConnectedApps.tsx
├── features/tokens/PersonalAccessTokens.tsx
├── features/tokens/CreateTokenDialog.tsx
├── core/tokens/token-api.ts
└── core/permissions/mcp-permissions.ts
```

`IntegrationsPage` hosts [ConnectedApps](../oauth/frontend-design.md) and `PersonalAccessTokens`. Each section owns its query and mutations. Share only the MCP tier definitions, labels and conversion between PAT tiers and OAuth scopes. See [Code and contracts](../../../AGENTS.md#code-and-contracts) for generated API types. Keep token creation and its one-time result local to the dialog.

## Request flow

| Action | Request | Web behavior |
| --- | --- | --- |
| Create | POST /api/tokens with name, scope and expiresAtUtc | Show `plaintextToken` once. Use `token` for metadata. Clear the secret and mutation result on close or account change. |
| List | GET /api/tokens | Use id for actions. Show name, tokenPrefix, scope and relevant timestamps. Do not expect a recoverable secret. |
| Revoke | DELETE /api/tokens/{tokenId} | Refresh the list on success. On failure, do not report revocation as complete. |

## Form and list rules

The dialog blocks dismissal while creation is pending. Its mutation puts the plaintext directly in dialog state and returns no secret to the mutation cache. Closing the dialog unmounts it. The protected route remounts its children when the session changes, discarding the previous session's dialog state.

- Reset to Read and 90 days each time the dialog opens. Send `read`, `write` or `manage`. Convert 30, 90 or 365 days to an absolute UTC timestamp at submission; send null only when the user selects no expiration.
- Show only the active items returned by the [backend](backend-design.md). Display creation time, expiry or "Never expires", and last use or "Never used". Do not build filters or a separate history view.
- Do not persist, log or copy the secret into the list cache. Key the list by user ID and invalidate it after successful creation or revocation. Never show the previous user's results after switching accounts.
- Revocation affects only the selected PAT, not connected apps or the first-party sign-in. There is no editing, custom date picker, automatic renewal or recovery flow.
