# Pages & Hierarchy — Frontend design

[Requirements](requirements.md) · [Backend contracts](backend-design.md) · [API type rules](../../../AGENTS.md#code-and-contracts)

## Workspace responsibilities

| Decision | Contract |
| --- | --- |
| P-T102 | `NotebookWorkspace.tsx` coordinates layout, access and navigation. Tree components and hooks own individual actions. Files below are relative to `clients/web/src/features/notebook/`, except `core/` paths relative to `clients/web/src/`. |
| P-T103 | Creation and renaming share `InlineTitleInput.tsx`. Address changes have a separate dialog because they can break links. |
| P-T104 | The URL selects the current page. TanStack Query owns the page tree and trash list. Page body loading and caching belong to the Block design, outside this module. Keep expansion, drag, inline input and dialog state local to the components that need them. Do not duplicate the tree in a separate store. |
| P-T105 | Tree interactions use local state and shared UI components, without a separate drag library or global page store. |

| File | Responsibility |
| --- | --- |
| `NotebookWorkspace.tsx` | Connect the sidebar, page content, dialogs and editor. |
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
| `core/pages/page-cache.ts` | Store page metadata and blocks separately from recovery drafts. The cache expires entries after seven days and evicts least recently used entries to stay within 100 entries and 32 MiB. The per-entry limit is 2 MiB. |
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

For roots A and F, children B and E under A, and C and D under B, reading order is A → B → C → D → E → F even when B is collapsed or a slug filter hides its children. Clearing the filter restores manual expansion and reveals the current path.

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
| P-T119 | Persist read page metadata and blocks in IndexedDB (`sharpnote-page-cache`, keyed by `userId:notebookId:pageId`, with throttled access updates) to hydrate TanStack Query immediately on revisit (SWR) while background refetching verifies freshness; exclude access-code-only notebooks from persistent IndexedDB storage (memory cache only). Never hydrate cached content over an already rejected query. When reading (not editing), wait 5 seconds on the current page before running a strictly serial (one request at a time) prefetch queue in `+1 → -1 → +2` order (or pages 1 and 2 while the current page is unresolved), immediately aborting in-flight unshared prefetch requests on navigation or edit entry. Clear affected IndexedDB entries on page save/import/refresh/trash, AI workspace mutation, notebook trash/leave/delete, access-code forget/invalidation, explicit sign-out, and automatic session invalidation. |

With roots A, B and C, trashing B while reading its child opens C. Restoring B does not leave C. A failed trash operation leaves the route unchanged.

## Safe tree actions

Use the complete active tree, not the filtered or expanded view, for descendant counts, cycle and depth checks, and destination placement. Resolve the selected node by ID in that tree. Use the trash entry's server-provided `descendantCount` for permanent deletion.

Capture the entry ID and original `trashedAtUtc` when opening permanent-delete confirmation. Pass the unchanged timestamp as `expectedTrashedAtUtc` through the generated API contract. Never replace it with a background refetch value or round it through a display date. On a stale confirmation, dismiss the obsolete prompt, refresh trash, explain that the entry changed and require fresh confirmation. Do not auto-submit.

For example, if only the parent matches a filter, both hidden descendants still count toward trash confirmation and neither is a valid move destination. A background trash refresh cannot retarget an open confirmation.

## Responsive page operations

| Decision | Contract |
| --- | --- |
| P-T99 | Keep drag feedback local and immediate. Capture reusable source facts such as subtree height at drag start. Avoid repeated full-tree walks during pointer movement. Only update the drop indicator when the target or placement changes. On a valid drop, show the new placement immediately, before the server responds. |
| P-T100 | Use TanStack Query optimistic updates for drag and menu moves through one shared move path, and for title and icon edits. Wait for server success before committing creation, slug changes, trash, restore or permanent deletion to the UI. The inline naming row is temporary UI, not an optimistically created page. |
| P-T101 | Allow only one pending move per notebook in the workspace. Prevent another drag or menu move while saving; keep reading and unrelated interactions available. No client-side move queue. |

On success, reconcile with server state in the background without briefly reverting to the old placement. On failure, undo only the affected optimistic change, explain the error and refresh authoritative state when necessary. Do not restore stale data after an account, notebook or access change. Preserve unrelated edits and unsaved editor content.

For example, if a rename succeeds while a move is pending and the move fails, only the placement rolls back. The saved title and current route survive. Neither rollback nor a late response can change a newly opened workspace. A conflicting background refresh must not undo a pending move. If access ends, a late result cannot bring protected content back.
