# Personal access tokens — requirements

[Feature guide](../../README.md) · [Frontend design](frontend-design.md) · [Backend design](backend-design.md)

**Requirement IDs:** AUTH-06, AUTH-07

## User needs

| ID | Expected behavior |
| --- | --- |
| AUTH-06 | Create, list and independently revoke scoped personal access tokens (PATs) for tools such as Pi or personal scripts. Tools do not need an active browser sign-in. |
| AUTH-07 | Manage PATs and connected apps in separate sections of one settings page. Only active PATs are shown. |

## Minimum feature set

- **Create:** enter a name, choose Read (default), Write or Manage, and choose 30 days, 90 days (default), 365 days or no expiration. No custom date picker. A non-expiring token stays valid until revoked.
- **Copy once:** show the full token only after successful creation. A lost token cannot be recovered. Revoke it and create another.
- **List:** show name, prefix, scope, creation date, expiry and approximate last use. Show "Never used" when appropriate. Each user can have at most 50 active tokens.
- **Revoke:** permanently delete the selected token. Do not show a history or a restore action. Expired tokens are hidden and do not count toward the limit.
- **No editing:** names, permissions and expiry cannot be changed. There is no renewal, rotation or regeneration flow.

A PAT can access MCP and explicitly permitted media operations, not general REST endpoints or account and credential management. The same cumulative Read, Write and Manage levels apply as for [OAuth](../oauth/requirements.md). A token never grants more than the user's rights to the target. It does not participate in sign-in renewal or OAuth grant replacement.

## Acceptance scenarios

- Create a token without changing the form defaults. It has Read access and expires in 90 days. Close the result and reopen the list: only the prefix is visible.
- Select no expiration explicitly. The token stays active until revoked. Signing out of the website does not revoke it.
- With 50 active tokens, creation fails. Once one expires or is revoked, another can be created.
- Revoke the token used by Pi. Pi can no longer use it. Other tokens, connected apps and sign-ins are unaffected.
- A read-only token cannot request a [file upload ticket](../mcp-uploads/requirements.md).
