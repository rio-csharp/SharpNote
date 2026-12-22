# OAuth app access — requirements

[Feature guide](../../README.md) · [Frontend design](frontend-design.md) · [Backend design](backend-design.md)

**Requirement IDs:** AUTH-04, AUTH-05, AUTH-07

## User needs

| ID | Expected behavior |
| --- | --- |
| AUTH-04 | Connect an MCP client such as the Gemini web app through the browser. Sign in and approve access in SharpNote without giving the app a password or manually copying a token. |
| AUTH-05 | Keep at most one active grant per user and verified client ID. A successful new grant replaces the old one, even from a different device. It does not combine permissions. |
| AUTH-07 | List and revoke active connections in personal settings without signing out of SharpNote. Do not show grant history or offer manual history deletion. |

## Client identity and permissions

Support both Dynamic Client Registration (DCR) and Client ID Metadata Documents (CIMD). The verified client ID identifies the app, not its display name. Two registrations with the same name but different IDs are separate connections.

Users can grant **Read** (default), **Write** (includes Read), or **Manage** (includes Write and Read), up to the level requested by the client. The user must still explicitly approve the request. Manage does not override the user's own access rights.

## Consent and replacement

Show the app, requested resources and permissions before consent. Warn the user if completing the connection will replace an existing grant. The last successful authorization code exchange wins, not the last click on the consent page. Declining, cancelling or leaving the flow incomplete must preserve the old grant.

An app can only access what the user may access and what the grant permits. Replacing or revoking one app's grant ends its ability to renew. It does not affect first-party sign-ins, other apps, personal tokens or another user's grant for the same app.

## Acceptance scenarios

- Authorize Gemini, then cancel a second authorization. The original connection still works.
- Replace read/write access with read-only access. The new grant cannot write. The old grant cannot renew. A Pi token and other apps are unaffected.
- Approve a replacement but never finish the code exchange. The previous connection still works.
- Complete two exchanges for the same user and client ID concurrently. Only the last successfully committed grant stays active. Permissions are not combined.
- Connect two clients with the same name but different IDs. Revoking one does not affect the other.
- When an app requests Manage, the initial selection is Read and the user can explicitly grant a higher tier. When it requests only Read, no higher tier is offered.
- Revoke a grant. It disappears from the active list and the app cannot renew. The user stays signed in to SharpNote. Expired and replaced grants are also absent.

## Revocation timing

OAuth access tokens last **15 minutes from issue**. Revocation or replacement stops renewal immediately. An existing token can retain its previous permissions for the remainder of its lifetime, including write access after a downgrade to read-only.
