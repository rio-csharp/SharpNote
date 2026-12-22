# Notebooks — requirements

[Feature guide](../../README.md) · [Frontend design](frontend-design.md) · [Backend design](backend-design.md)

## Ownership and reading

Each notebook has one owner. Only the owner can edit the notebook or its contents, publish it, manage sharing, upload files to it, or move it to the trash. All other access is read-only. Access applies to the entire notebook, including its page tree, pages and associated media.

| ID | Expected behavior |
| --- | --- |
| NB-01 | A private notebook with no direct grants or active access code is readable only by its owner. It does not appear in the public list. |
| NB-02 | Any owner can publish a notebook. A visitor can discover public notebooks from the home page and open one without registering or signing in. |
| NB-03 | An owner can let someone read a private notebook through a share link or an access code without making it publicly discoverable. |
| NB-04 | The owner can grant a registered user immediate read access by username. The notebook appears in the recipient's **Shared with me** list without an invitation or acceptance step. |
| NB-05 | The owner can list recipients and revoke an individual share. A recipient can leave a shared notebook. Either action ends that account's direct grant without changing ownership, deleting content or affecting other readers. |

A direct share belongs to a registered account. There are no pending shares for unknown usernames. The owner cannot share with themselves. Sharing twice with the same person produces one entry.

Reading through one route does not confer access through another. Ending a direct share removes it from **Shared with me**. The person can still read public content or use an independently valid sharing credential.

## Link and code sharing (NB-03)

- A private notebook has at most one active access code. The owner can enable sharing, view and copy the current code or link at any time, regenerate the code, or disable sharing.
- The system generates 16 random characters displayed in four groups of four. A visitor can open the share link directly or enter the same code at the ordinary notebook address. Neither path requires an account. Anyone who receives a forwarded link or code can read the notebook.
- There is no scheduled expiry. Copying a link does not issue a new code. Regeneration invalidates all previous copies together. Disabling sharing removes the code. Neither action changes direct account grants.
- Publishing deletes the code. Making the notebook private again does not restore it. The owner must explicitly enable sharing to issue a fresh code.
- Visitors can read across pages and refresh in the same tab without retyping a valid code when tab storage is available. If storage is blocked, they can still read but must re-enter the code after a reload. Forgetting a code in one tab does not disable sharing for others.
- Changing the slug changes the share link but leaves the active code valid at the new address. Old links do not follow the notebook to its new address.

## Metadata and addresses

| ID | Expected behavior |
| --- | --- |
| NB-06 | A title is sufficient to create a notebook. Every notebook starts private, including those created through MCP. Publishing requires a separate owner action. Titles are required, at most 120 characters, and unique per owner after trimming and ignoring case. Preserve the displayed case. |
| NB-07 | The owner may add a plain-text description of up to 2,000 characters and a single emoji icon. The icon is separate from the title. Cover images are outside scope. |
| NB-08 | The owner may choose a URL slug or let the server generate one. Renaming the notebook never changes its address. An explicit slug change releases the previous address for reuse without an alias or redirect. |
| NB-09 | Trashed notebooks reserve their titles and slugs until permanent deletion. A different owner can use the same title or slug. |
| NB-10 | Last activity is the later of the notebook's own metadata update and the most recent update among its non-trashed pages, including edits made through tools. With no such pages, use the notebook's own update. Removing the newest page can move last activity backward. Reading, searching, sharing, pinning, unattached uploads, unchanged saves and moving the notebook into or out of the trash do not count. |

## Trash and restoration

| ID | Requirement |
| --- | --- |
| NB-11 | Only the owner can move an active notebook to the trash or restore it. Moving it to the trash preserves its content. |
| NB-12 | Moving a notebook to the trash makes it private, revokes all direct shares and invalidates its access code and share link. |
| NB-13 | Restore the notebook as private. Neither publication, direct grants nor the previous access code return. The owner must explicitly publish or share again. |
| NB-14 | Keep trashed notebooks until the owner permanently deletes them. There is no automatic expiry. |
| NB-15 | Files in trashed notebooks still count toward the owner's storage quota. Moving a notebook to the trash does not free space. Quota is released only as storage is actually freed. |
| NB-16 | The owner can inspect metadata in the trash, restore the notebook or permanently delete it. Nobody, including the owner, can open, search within or edit its content while it is in the trash. |
| NB-17 | Only the owner using an official client can permanently delete a notebook from the trash. Require the full title for confirmation in the client. MCP cannot permanently delete notebooks, even with Manage scope. Deletion is irreversible, removes all pages, blocks and related notebook records, and releases the title and slug. |
| NB-18 | Delete notebooks individually. There is no bulk delete or empty-trash action. |

## Notebook lists and pinning

| ID | Requirement |
| --- | --- |
| NB-19 | Offer **My notebooks**, **Shared with me**, **Public notebooks** and **Trash**, in that order. My notebooks includes all active notebooks owned by the caller, including public ones. Public notebooks includes every active public notebook, including the caller's. Trash is owner-only. |
| NB-20 | At `/`, show My notebooks to signed-in users and Public notebooks to visitors. Visitors see public discovery without a one-tab navigation bar. |
| NB-21 | An explicit `?tab=mine`, `?tab=shared`, `?tab=public` or `?tab=trash` selects the corresponding accessible list. Support reload, bookmarks and browser history. Do not persist the last tab as a preference. |
| NB-22 | Shared with me lists active direct account grants only. Opening a share link or entering a code does not add a notebook. |
| NB-23 | A directly shared notebook stays in Shared with me when published. It can appear in both shared and public lists. |
| NB-24 | Owners can pin and unpin their own active notebooks. Show pinned notebooks first in My notebooks. Pinning is private, does not change the last-updated time and does not affect any other list. No manual reordering or separate pinned list. |
| NB-25 | Do not add separate categories for recent visits, favorites, archived notebooks, tags or custom groups. |

## List search, ordering and pagination

| ID | Requirement |
| --- | --- |
| NB-26 | Filter only the current notebook list. Offer a separate entry point for global content search. Typing in the list filter must not trigger a content search. |
| NB-27 | Match a literal substring of the title or description, ignoring case and surrounding whitespace in the query. Do not match slugs, owner names, icons, page titles or body text. |
| NB-28 | Apply the filter after 300 ms without input. Cancel obsolete requests. Clearing the filter restores the full list. Changing the query resets the page; switching lists clears the query and resets the page. Do not save a separate search history. |
| NB-29 | Use a fixed order per list, without a sort selector, saved preference or explicit sort parameter. |
| NB-30 | My notebooks shows pinned notebooks first, most recent activity first within each group. Order Shared with me by newest grant, Public notebooks by most recent activity and Trash by most recent move to trash. Break ties by notebook ID. |
| NB-31 | Filtering preserves the list order. Do not rank matches by relevance. |
| NB-32 | The web app shows 12 notebooks per page with previous and next controls and the current and total page counts. Do not offer a page-size selector or infinite scroll. Clients can specify page size in the API. |
| NB-33 | Represent list, query and page in the URL using `tab`, `q` and `page`. Default to page 1. Reload and browser navigation restore the selected view. If the last item on the last page disappears, return to the last valid page. |
| NB-34 | Moving a notebook to the trash clears its pin. Restoring the notebook does not pin it again. |

## Scope

Notebook readers cannot edit, manage other readers or publish content. Collaborative editing, delegated management, invitations and publishing individual pages are outside scope. Notebook permissions are independent of [OAuth and PAT scopes](../../architecture.md#access-boundaries).

## Acceptance scenarios

- Create notebooks through the web app and MCP. Neither appears in public discovery until the owner explicitly publishes it. Publishing removes the access code but preserves direct grants.
- A signed-out visitor opens the home page, finds a public notebook and reads a page with images. A private notebook is absent from that list.
- A valid share link or access code lets a visitor read a private notebook without adding them to the account recipient list.
- An owner shares a private notebook with a registered username. On the next load, the recipient sees it in **Shared with me** and can read it without accepting anything. A second share does not duplicate the entry.
- An unknown username produces no grant. Registering that username later does not give access.
- A reader cannot edit a page, upload an attachment or change sharing, even through a direct API request or a tool with Manage scope.
- With two named readers and no other access path, revoke one share. That reader's next request is denied; the other reader still has access. If the second reader leaves, only the owner retains access.

## List acceptance scenarios

- Open a bookmarked public list while signed in, reload it, then open `/` separately. The bookmark stays public; the new home view shows My notebooks.
- Open a private notebook by code. It does not appear in Shared with me. After a direct grant and publication, it appears in both Shared with me and Public notebooks.
- Pin an older public notebook. It moves ahead of unpinned notebooks in the owner's list without changing its timestamp or public position. Another reader cannot pin it. Repeat the same pin request and verify that it stays pinned. Unpin twice and verify that it stays unpinned.
- Filter My notebooks by a word found only in a page body. The notebook does not match and no global search runs. Match the same word in a description regardless of case.
- Open `/?tab=public&q=English&page=2` with 13 matching notebooks. Verify that the last result appears alone. Navigate to the notebook and back, then switch lists and verify that both query and page reset.
- Trash the only notebook on page 2. The list returns to page 1. Restore a previously pinned notebook and verify it is unpinned.

## Trash acceptance scenarios

- An authorized MCP client can trash and restore the owner's notebook. Even with Manage scope it has no permanent-delete tool and cannot use the first-party deletion endpoint.
- Move a notebook with files to the trash. Verify that quota usage does not decrease. Restore without a second confirmation.
- Attempt permanent deletion of an active notebook and verify that it remains intact. In the trash, verify that an incomplete title cannot confirm deletion. Delete one notebook and verify that its title and slug are reusable and other trashed notebooks remain intact.

- Trash a public notebook with a direct recipient. It disappears from public discovery and the recipient's shared list. Restore it and verify that only the owner can read it.
- Trash a private notebook shared by code. Neither the old code nor the old share link works after restoration.
- Leave a notebook in the trash for an extended period. Its metadata remains visible to its owner, but direct page URLs, content searches and MCP requests cannot reveal its contents. Restore it to read its pages again.

## Metadata acceptance scenarios

- Create a notebook with only a Chinese title. It has a usable address and is private. Change its title and icon: the address stays the same.
- Create "English", then try " english " as the same owner, including while the first notebook is in the trash. Both attempts fail. Another owner can use the title.
- Change a slug explicitly. The previous address does not redirect and may later resolve to another notebook. An unavailable custom slug is rejected rather than silently changed.
- Create an empty notebook. Last activity starts at creation. Edit a page through the editor or MCP, then change the notebook title. Each later edit becomes the displayed activity. Reading or copying a share link does not advance it.
- Trash the most recently edited page. Verify that activity falls back to the latest remaining page or notebook metadata update, whichever is later. Trashing and restoring the entire notebook preserves its activity.

## Link and code acceptance scenarios

- Copy a link, reopen the owner panel and copy it again. Both copies work for signed-out visitors, and the displayed code works with the ordinary address.
- Regenerate the code. The previous link and manual code no longer grant access, even after a reader refreshes a tab that remembered the old code. The new link and code work. Disabling sharing stops both, but a named reader retains access.
- Publish a shared notebook. Anyone can read it while public, regardless of the old code. Make it private again: neither the old link nor the old code grants access to a visitor without a direct grant.
