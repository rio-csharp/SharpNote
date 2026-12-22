# Notebooks — frontend design

[Requirements](requirements.md) · [Backend design](backend-design.md) · [Feature guide](../../README.md)

**Scope:** NB-01 through NB-34. The web app distinguishes who can edit from how a reader gained access.

## Files and state

Paths are relative to `clients/web/src/`.

| File | Responsibility |
| --- | --- |
| `features/home/Home.tsx` | Compose the list, URL filters, pagination and dialogs. Offer public discovery without a sign-in gate. Delegate API calls and form state; do not run content search. |
| `features/home/NotebookCard.tsx` | Open a notebook. Offer **Leave** for a direct recipient in **Shared with me**, not owner actions. |
| `core/notebooks/NotebookFormModal.tsx` | Manage create and metadata form values, input validation and field conflicts. Keep URL changes separate. |
| `features/home/DeleteNotebookDialog.tsx` | Confirm permanent deletion of one trashed notebook and keep the title input local. |
| `core/notebooks/NotebookPanel.tsx` | Owner-only sharing controls: username input, active recipients and individual revoke actions. Keep public visibility and link/code sharing distinct from account grants. |
| `core/notebooks/notebook-api.ts` | Call notebook list, read, management and [sharing endpoints](backend-design.md#direct-sharing-http-contracts) through the HTTP client. Use OpenAPI DTOs generated with `npm run api:types` and imported from `@core/api`. |
| `core/notebooks/access-code-storage.ts` | Remember a verified code in `sessionStorage` under `sharpnote.accessCode:<userName>/<slug>` using normalized names. Fall back to memory if storage is unavailable. |
| `features/notebook/AccessCodeGate.tsx` | Accept manual input and use the same notebook GET as the share link. |
| `features/notebook/NotebookWorkspace.tsx` | Render the page tree, content and media for readers. Enable editing, upload and management only when the server reports owner access. |

TanStack Query owns server lists. Scope private queries to the current account and recipient lists to the notebook as well. Keep input, submission state and validation feedback local to the sharing panel. No role selector, invitation inbox or acceptance flow.

### Query and mutation ownership

Use the router for navigation state, TanStack Query for remote data and component state for open dialogs and form drafts. Do not duplicate list data in a global store. Use [server response fields](backend-design.md#read-and-list-responses) rather than inferring access from the selected tab.

| Successful operation | Cache action |
| --- | --- |
| Create or pin | Refresh all affected pages of My notebooks, not just the visible page. |
| Edit metadata, slug or visibility | Refresh notebook details and affected lists. Remove stale URL lookups when the slug changes. |
| Grant, revoke or leave | Refresh affected recipient or shared lists. Recheck access before showing private content after a grant ends. |
| Trash, restore or permanently delete | Remove stale notebook content and refresh affected owned, shared, public and trash lists. |
| Change account | Discard account-specific dialogs, private results and pending responses belonging to the previous session. |

## Metadata and addresses (NB-06 through NB-10)

- `core/notebooks/NotebookFormModal.tsx` requires only a title. Offer a single optional emoji and a plain-text description. Offer a custom slug under **More options**. Omit an empty slug and never send visibility on creation. Use the returned slug for navigation. Publish only through a separate owner action using `PUT /api/notebooks/{id}/visibility`. Explain that publishing invalidates the share link and code.
- Show the default notebook icon if none is selected. Keep the icon separate from title text, sorting and search. Do not request a cover image.
- Edit metadata separately from the URL. Warn before changing the slug that old links will not redirect. On success use the returned address and refresh affected lists. Keep the form values on conflicts and identify the conflicting field. Explain when a trashed notebook reserves the value.
- Render the server's `lastActivityAtUtc` for list activity, not the notebook's own `updatedAtUtc`. Keep the server order and refresh affected summaries after successful changes. Do not fetch pages to calculate activity or assume that it only increases. Trash uses the move-to-trash time for ordering.

## Notebook lists and pinning (NB-19 through NB-25)

- In `features/home/Home.tsx`, derive the list from the URL and account state. Use `mine`, `shared`, `public`, `trash` in that order. Default to `mine` for signed-in users and `public` for visitors. Hide the tab bar for visitors and never request a private list anonymously.
- Use router navigation for explicit tab changes. Read the URL on reload and history navigation. Do not save tab selection in browser storage. Keep query results separate by account and list.
- Show pin and unpin actions and a pinned indicator only in My notebooks. Submit the desired `isPinned` value to `PUT /api/notebooks/{id}/pin`. On 204 refresh the owned list; do not reorder a single page locally. Preserve the current state on failure and show the error. No drag handles or additional list categories.

## Filtering and pagination (NB-26 through NB-34)

- Use the router's search parameters as the source of truth for the applied list view. For example, `/?tab=public&q=English&page=2` maps to the public list with `search=English&page=2&pageSize=12`. Omit an empty `q` and the default page 1. Do not persist these values in a separate store.
- Keep only the pending input locally. Trim and apply it after 300 ms using history replacement. Reset to page 1 on a query change. Clear the input, query and page on tab changes. Cancel pending input updates on navigation so they cannot overwrite a restored URL.
- Include the account, list, applied query and page in the query key. Forward the cancellation signal to the list request. Render the server order without sorting or ranking. The global search entry point is separate; the list filter never queries page content.
- Show Previous, current page of total pages, and Next when multiple pages exist. Disable navigation beyond the available range. After a mutation, refresh affected lists and replace an out-of-range page with the last valid one, or show the empty state on page 1.
- After restoration, display the notebook without a pin. Do not restore a cached pin preference.

## Trash and restoration

- Confirm moving a notebook to the trash. Explain that publication, direct shares and shared links will not return on restoration and that files still count toward storage usage. Restore without a confirmation dialog.
- For permanent deletion, display the title and warn that all pages will be lost irreversibly. Enable confirmation only when the entered text matches the full title. This check is local: send only the notebook ID in the delete URL. On success, refresh the trash list. Do not offer bulk deletion or assume that file storage has already been released.
- Show the owner the notebook's icon, title, description and trash date. Offer restore and permanent deletion, not an editor, preview or read-only workspace. Explain that restoring is required to read the content.
- After a successful move, leave any open workspace and invalidate cached content and affected lists. On restoration, display the notebook as private without reusing cached sharing settings. Do not show an expiry countdown.

## User flows

- **Public visitor:** open the home page, browse public notebooks and follow a notebook URL without signing in. A private notebook does not appear in discovery. A share link or valid code can open private content for reading, not editing.
- **Owner:** enter a registered username and submit `{ recipient }`. Show the returned recipient once and refresh the list after a successful grant or revoke. Do not change visibility as a side effect of sharing.
- **Recipient:** load **Shared with me** to see active grants. Opening a notebook grants no owner controls. After a successful leave, refresh the shared list and invalidate cached access for that notebook. Leaving does not delete the owner's content.
- **Authorization (NB-T15–NB-T18):** use `accessKind === 'owner'` to show editing, upload and management controls. Treat `public`, `shared` and `access-code` as read-only. A public read does not imply the absence of a direct grant. Offer **Leave** from the shared list based on membership, not the workspace read path.
- **Unavailable content:** use one generic view for a missing or inaccessible notebook. Offer manual code entry, a sign-in link for visitors and a way back home without disclosing visibility or whether a code exists.
- **Access changes:** use the server's access result rather than assuming every signed-in visitor owns the notebook. On a denied read, stop displaying protected content and refresh the affected list. A public or otherwise authorized read may still succeed after a direct share ends.

## Link and code sharing (NB-03)

- **Owner:** for private notebooks, show one sharing control with **Enable**, **Copy link**, **Copy code**, **Regenerate** and **Disable** as appropriate. Load the [current code](backend-design.md#link-and-code-sharing-nb-03) when reopening the panel. Copying never regenerates it. Explain that anyone with the link or code can read and that regeneration or disabling invalidates all copies.
- **Unavailable credential (NB-T36):** if the owner cannot retrieve an enabled code, explain that the code is unavailable rather than disabled. Hide copy actions, keep **Regenerate** and **Disable** available and never trigger either automatically.
- **Visibility:** publishing clears the active code and the panel's cached value. A public notebook uses its ordinary URL. Switching back to private leaves link sharing off until explicitly enabled.
- **Link (NB-T21–NB-T22):** build the current notebook URL with `#code=ABCD-EFGH-JKMP-QRST`. Extract the candidate on entry and replace the current history entry without the code before routing, analytics, sign-in redirects or requests. Preserve the path, query and unrelated anchors. Never include the candidate in return URLs, query keys or logs.
- **Visitor (NB-T23–NB-T27):** use the [share link and read contract](backend-design.md#share-link-and-read-contract) for both link and manual input. Submit the normalized candidate as `X-Notebook-Code` on the ordinary notebook GET. Do not let a cached successful read stand in for this request. Remember the candidate only when the response for that target reports `accessKind: "access-code"`. Discard unverified candidates even after a successful owner, public or shared read. If tab storage is unavailable, keep the confirmed code in memory only until reload or page close.
- **Address change (NB-T28):** warn the owner that links using the old slug will no longer open this notebook. Copy links using the new slug and the same active code. Do not transfer a visitor's remembered code to another address.
- **Reading:** send the verified code as `X-Notebook-Code` on reads that depend on it, including the page tree, page content and associated media authorization. Reuse it across page navigation and reloads in that tab. **Forget code** clears the local copy and any content accessible only through it, not the server grant.
- **Failure:** on confirmed rejection, forget the invalid code and allow manual entry if no independent access path applies. Do not treat a network outage as a rejected code. Retry without regenerating a code or changing sharing state.

## Failure handling and checks

On a notebook edit conflict (409), keep the user's input and offer to reload the current notebook before resubmitting. Do not automatically replay the change. Distinguish concurrency conflicts from title and slug validation errors.

Keep the username editable and explain invalid, unknown or self-targeted recipients. Prevent repeated submission while a request is pending. On a network error, keep the last confirmed list and offer retry; do not report success. Never show one account's private results after switching accounts.

Test private creation without a visibility control, explicit publication, pin and unpin, trash and title confirmation. Verify that pin failures leave the list unchanged and that switching accounts discards pending forms. Test signed-out public discovery, owner sharing by username, duplicate submission, failed revoke, leaving, and read-only rendering for every non-owner access path. Test automatic link opening, manual entry, tab reload, forgetting a code, invalidation of both entry paths and the public-to-private transition. Verify that an invalid candidate is not saved on an independently authorized read and that the code never enters a login return URL.
