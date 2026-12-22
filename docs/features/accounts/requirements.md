# Accounts and sessions — requirements

[Feature guide](../../README.md) · [Frontend design](frontend-design.md) · [Backend design](backend-design.md)

**Requirement IDs:** AUTH-01, AUTH-02, AUTH-03, AUTH-07

## User needs

| ID | Expected behavior |
| --- | --- |
| AUTH-01 | When registration is open, users can register with an email address, username, password and display name. Users can sign in with either their email address or username and their password. Closing registration does not block existing users. |
| AUTH-02 | Independent sign-ins on different devices, browsers or profiles do not sign each other out. Tabs sharing the same browser storage use one account at a time. |
| AUTH-03 | Successful renewals keep a sign-in active without a fixed cutoff from the original sign-in date. After expiry, users must sign in again. |
| AUTH-07 | In personal settings, users should be able to identify their current sign-in, end selected or other sign-ins, and separately manage [connected apps](../oauth/requirements.md) and [personal tokens](../personal-access-tokens/requirements.md). The release scope of remote session management is pending. |

## What signing out means

A sign-in is not a physical device. Two independent browsers on one computer can have two sign-ins. Clicking **Sign out** ends the current sign-in. Closing a browser window or tab is not a sign-out request.

| Action | What ends | What stays active |
| --- | --- | --- |
| Sign out here | Current sign-in | Other sign-ins, app grants and personal tokens |
| End a selected sign-in | The chosen sign-in | All other sign-ins, app grants and personal tokens |
| Sign out everywhere else | Other first-party sign-ins | Current sign-in, app grants and personal tokens |

## Browser tabs and recovery

Signing in, switching accounts or signing out in one tab updates the other tabs that share the same SharpNote browser storage. Renewing access in one tab should not interrupt another tab using the same account. A normal reload or browser restart should restore a valid saved sign-in.

Web sign-in and registration require a browser with Web Locks and permission to read and write local storage. If either becomes unavailable, explain how to restore access and offer **Retry**. Public notebooks remain readable without signing in. Do not treat lost storage access as a confirmed sign-out.

A temporary network error is not a sign-out. Offer a retry. If the browser cannot safely coordinate access or the saved sign-in is inconsistent and cannot be trusted, SharpNote may ask the user to sign in again rather than guess which account or credential to use.

## Acceptance scenarios

- Sign in on a phone and in a desktop browser. Click **Sign out** on the website. The phone can still open notes. The website shows the signed-out state and asks for sign-in before opening private notes.
- Sign in with two browsers on one computer. Each sign-in can be managed separately.
- Open tabs A and B in one browser profile. Sign in, change accounts, then sign out in A. B follows each change without a manual reload. A separate browser stays signed in.
- Both tabs need to renew at once. With browser coordination available, both continue under the same account without asking the user to sign in again.
- Go offline during renewal. The app offers a retry instead of declaring the user signed out. If the session is later confirmed invalid, ask for sign-in.
- Renew a sign-in several times within the allowed window. It remains one sign-in. Its age alone does not force another login.
- Try to renew an expired or revoked sign-in. It stays inactive.
- Sign out everywhere else. The current sign-in, connected apps and personal tokens still work.

## Revocation timing

Signing out clears the client's signed-in state and stops further renewal of that session. An already issued access token can remain valid until it expires. Ending a remote session therefore does not guarantee an immediate stop to all access.

## Deferred account features

The following features are outside the minimum account scope:

- Change the display name, username or email address.
- Change or reset a password, recover an account or verify an email address.
- Delete an account, sign in through a third-party identity provider, or use MFA or passkeys.

Third-party sign-in is separate from granting an MCP client access to SharpNote. The latter remains in scope.

## Open questions

- Which details help users tell sign-ins apart? History retention and cleanup are deferred.
