# Pages & Hierarchy — Frontend design

See [requirements](requirements.md) and [backend contracts](backend-design.md). Work within the existing notebook workspace and use generated API types from `@core/api`.

## Workspace responsibilities

| Decision | Contract |
| --- | --- |
| P-T102 | Split the existing workspace by responsibility under `clients/web/src/features/notebook/`. Keep layout and coordination in the workspace, not individual tree actions. |
| P-T103 | Use the same inline naming interaction for creating and renaming a page. Use a dedicated slug dialog rather than a general page form. |
| P-T104 | The URL selects the current page. TanStack Query owns the page tree and trash list. Page body loading and caching belong to the Block design, outside this module. Keep expansion, drag, inline input and dialog state local to the components that need them. Do not duplicate the tree in a separate store. |
| P-T105 | Reuse existing dependencies and UI primitives. No new drag library, global page store or state management dependency. |

| File | Responsibility |
| --- | --- |
| `NotebookWorkspace.tsx` | Coordinate workspace layout, notebook access, navigation and the existing editor boundary. |
| `WorkspaceSidebar.tsx` | Compose sidebar navigation, tree filtering and entry points. |
| `PageTree.tsx` | Render the hierarchy and own drag feedback and drop handling. |
| `PageTreeItem.tsx` | Render a node, its menu and the inline naming field. |
| `PageMoveDialog.tsx` | Select a valid destination or notebook root. |
| `PageTrashModal.tsx` | List trash entries, restore and confirm permanent deletion. |
| `PageSlugDialog.tsx` | Edit the address and explain link changes. |
| `use-page-navigation.ts` | Resolve entry, current page, previous/next navigation and route changes. |
| `use-page-prefetch.ts` | Hydrate cached pages from IndexedDB and run delayed, strictly serial background prefetching. |
| `use-page-mutations.ts` | Coordinate writes, optimistic cache changes, reconciliation and rollback. |
| `page-tree-utils.ts` | Pure tree transforms and placement calculations. |
| `core/pages/page-cache.ts` | IndexedDB page + blocks cache with per-user isolation, 100-entry LRU eviction, and 7-day TTL. |
| `core/query/notebook-cache.ts` | Centralize targeted TanStack Query invalidation for page edits and AI workspace mutations. |

## Navigation and filtering

| Decision | Contract |
| --- | --- |
| P-T106 | Start collapsed except for the current page's ancestors. Reveal the ancestor path on navigation. |
| P-T107 | Keep manual expansion state only for the current workspace. Do not persist it across visits. |
| P-T108 | Filter the already loaded tree locally by title or slug without a server search. |
| P-T109 | Show matching nodes with their ancestors temporarily expanded. Clearing the filter restores manual expansion, revealing the current path if navigation changed. |
| P-T110 | Disable drag reordering while a filter is active. Hidden siblings must not affect drop placement. |
| P-T111 | Previous and next follow the complete active tree in pre-order, including empty parents. Filtering and collapse never change reading order. |

**Acceptance:** For roots A and F, children B and E under A, and C and D under B, read A → B → C → D → E → F. Collapse B and filter by a slug; traversal still follows the full sequence. Clear the filter and verify manual expansion is preserved and the current path is visible.

## Tree cache and route changes

| Decision | Contract |
| --- | --- |
| P-T112 | Scope cache changes to the affected notebook and operation via `core/query/notebook-cache.ts` (`pageKeys`). Refresh the tree on create, trash and restore; refresh trash entries on trash, restore and permanent deletion (permanent deletion alone does not change the active tree); reconcile moves in the background. After a page save or import, invalidate the tree, active `by-id` metadata, notebook search, and global search (`['notes-search', null]`) without re-invalidating the already-refreshed blocks query. On AI workspace mutations, invalidate tree, `by-id`, `blocks`, and `trash` prefixes for the notebook alongside notebook and global search caches. |
| P-T113 | Patch the affected tree node on title or icon changes without reloading the whole tree. Reconcile with the saved field without overwriting unrelated edits. |
| P-T114 | After a successful slug change, update the tree node and replace the URL if that page is still active. Do not navigate away from another page. |
| P-T115 | When a successful trash operation removes the current page or an ancestor, open the first page after the removed subtree in the full pre-order traversal. Otherwise use the preceding page if no successor exists. Show the empty notebook state if none remain. Keep the current page when trashing an unrelated branch. |
| P-T116 | Restore without navigating away from the current page. |
| P-T117 | Isolate tree and trash state by notebook and access context. Cancel or disregard obsolete requests and clear inaccessible state after account or access changes. Never use an access code in a query key. |
| P-T118 | Clicking the notebook title in `WorkspaceSidebar` or the centered page title in `WorkspaceHeader` copies the title text to the clipboard with transient confirmation feedback instead of navigating. Keep the header breadcrumb notebook link for navigating to the notebook entry point. |
| P-T119 | Persist read page metadata and blocks in IndexedDB (`sharpnote-page-cache`, keyed by `userId:notebookId:pageId`, 100-entry LRU with throttled access updates, 7-day TTL) to hydrate TanStack Query immediately on revisit (SWR) while background refetching verifies freshness; exclude access-code-only notebooks from persistent IndexedDB storage (memory cache only). Never hydrate cached content over an already rejected query. When reading (not editing), wait 5 seconds on the current page before running a strictly serial (one request at a time) prefetch queue in `+1 → -1 → +2` order (or pages 1 and 2 on initial notebook open), immediately aborting in-flight unshared prefetch requests on navigation or edit entry. Clear affected IndexedDB entries on page save/import/refresh/trash, AI workspace mutation, notebook trash/leave/delete, access-code forget/invalidation, explicit sign-out, and automatic session invalidation. |

**Acceptance:** With roots A, B and C, open a child of B and trash B. Show C, not a child of B. Restore B without leaving C. Verify fallback when deleting the last branch, no navigation on failed trash and no late response or rollback from a previous account changing the current tree.

## Safe tree actions

Use the complete active tree, not the filtered or expanded view, for descendant counts, cycle and depth checks, and destination placement. Resolve the selected node by ID in that tree. Use the trash entry's server-provided `descendantCount` for permanent deletion.

Capture the entry ID and original `trashedAtUtc` when opening permanent-delete confirmation. Pass the unchanged timestamp as `expectedTrashedAtUtc` through the generated API contract. Never replace it with a background refetch value or round it through a display date. On a stale confirmation, dismiss the obsolete prompt, refresh trash, explain that the entry changed and require fresh confirmation. Do not auto-submit.

**Acceptance:** Search for a parent whose two descendants do not match. Trashing it still requires confirmation for both descendants. The move dialog must not allow a hidden descendant as the destination. A background trash refresh must not retarget an open confirmation.

## Responsive page operations

| Decision | Contract |
| --- | --- |
| P-T99 | Keep drag feedback local and immediate. Capture reusable source facts such as subtree height at drag start. Avoid repeated full-tree walks during pointer movement. Only update the drop indicator when the target or placement changes. On a valid drop, show the new placement immediately, before the server responds. |
| P-T100 | Use TanStack Query optimistic updates for drag and menu moves through one shared move path, and for title and icon edits. Wait for server success before committing creation, slug changes, trash, restore or permanent deletion to the UI. The inline naming row is temporary UI, not an optimistically created page. |
| P-T101 | Allow only one pending move per notebook in the workspace. Prevent another drag or menu move while saving; keep reading and unrelated interactions available. No client-side move queue. |

On success, reconcile with server state in the background without briefly reverting to the old placement. On failure, undo only the affected optimistic change, explain the error and refresh authoritative state when necessary. Do not restore stale data after an account, notebook or access change. Preserve unrelated edits and unsaved editor content.

**Acceptance:** Start a move, successfully rename a node, then reject the move. Restore only the affected placement, retain the saved title and keep the user's current route. Repeat after switching notebooks; neither rollback nor a delayed response may alter the new workspace.

**Acceptance:** Simulate a delayed move response (e.g. 500 ms). Verify the new position is visible before the response, a second move cannot start, and reading still works. Exercise success, rejection, a conflicting refetch and access loss during a pending move. Check rollback, retained inputs and no stale content. Profile drag feedback on a large tree before adding further optimizations. These are preventive checks, not a claim of an observed latency defect.
