# Blocks — Frontend design

See [requirements](requirements.md), [backend contracts](backend-design.md), and [file storage frontend design](../storage/frontend-design.md). Use generated types from `@core/api` as described in [Code and contracts](../../../AGENTS.md#code-and-contracts).

## Identity and local edits

| Decision | Contract |
| --- | --- |
| B-T02 | The editor assigns a stable UUID to each new block before sending the batch. Retrying the same insert reuses that `blockId`, even when the batch-local `tempId` changes ([B-T12](backend-design.md#operations-protocol-and-ordering-exposure)). Identical text does not imply identical blocks. |
| B-T19 | Render `footnoteRef` as a superscript reference that reveals the matching `footnote` block's content inline on click/popover instead of forcing a jump to the bottom of the page. Keep the `footnote` block editable in place and compatible with Markdown `[^id]:` syntax. |

## Diffing, ordering, and empty body

| Decision | Contract |
| --- | --- |
| B-T21 | Diff the edited document against the server snapshot from the start of editing, not a newer snapshot that may contain unseen changes from another device. Preserve server order within each `parentBlockId` group without storing sort keys. After a successful save, refetch the blocks for the next baseline. A failed refresh requires another read, not another write. |
| B-T22 | In `diffBlocksToOps`, pass `baseVersion` on every `update`, `move`, and `delete` operation (using `expectedVersions` for deferred updates). For a subtree delete, include `expectedDescendants` with each deleted descendant's `blockId` and `baseVersion`, excluding children moved out before deletion. Pass explicit `parentBlockId` (or `null` for root) on `insert` and `move`. Use `afterBlockId: null` for the first sibling position; never emit empty string `""`. Generate minimal same-parent moves (`O(n log n)`) and schedule dependent inserts, moves, and deletes so every intermediate document state satisfies the backend's 10-level depth, parent, and sibling constraints. |
| B-T23 | Normalize a local document consisting solely of one empty root paragraph to an empty block list `[]` before diffing, regardless of whether the saved baseline is empty or non-empty. Clearing a page down to one empty paragraph therefore deletes the saved blocks and restores the automatic child directory ([P-01](../pages/requirements.md#empty-parent-pages)). |
| B-T24 | Handle omitted or null `marks` as `[]` in `span-adapter.ts` and block normalization (matching B-T17). Handle omitted `table.header` as no header row. |
| B-T25 | Keep both Markdown and native JSON import/export entry points in the web editor (`EditorHeaderActions.tsx` and `PageImportModal.tsx`) for B-08. |
| B-T26 | Keep `block-api.ts` aligned with generated `@core/api` request and response types; do not add `sortKey`, `rekeyed`, or block timestamp fields. Retain local discriminated unions only where needed to narrow `type` and `content` inside the editor. |
| B-T27 | On HTTP 409 conflicts from `applyBatch`, preserve the user's unsaved view, offer a "Download draft JSON" action (flushing pending inline inputs first), and require danger-toned confirmation before discarding local edits to reload latest. Lock editing and saving while a conflict reload is in flight, restoring edit mode and keeping the draft if reload fails. Require `blocksVerified` before entering normal editing, and keep explicit 401/403/404 access rejections effective across failed retries until an authorized read succeeds. On import (`use-page-editor-io.ts`), cancel pending block queries in `onMutate` and `onSuccess` before writing imported blocks into TanStack Query cache, restart block refresh on `onError`, and keep the import modal mounted so pasted input is preserved. |

## Recovery when the save outcome is unknown

When a write loses its response (network error, status 0) and the client is still online, the editor requests the blocks once. The read supplies the new baseline only when all submitted block IDs, normalized contents, parents and sibling order match. Matching text alone is insufficient. If newer local edits exist, keep the editor open and save the draft against that confirmed baseline; otherwise finish the save.

If the client is offline, the read fails or the documents differ, the save remains unconfirmed and the editor keeps the local work. If the user discards their edits after a failed read, offer a read retry before enabling editing again. The client does not automatically resend the batch: even an unchanged server snapshot cannot prove the original write will not commit. Explicit conflicts still follow B-T27.

## Local drafts

| Decision | Contract |
| --- | --- |
| B-T30 | Keep unsaved editor drafts strictly local in IndexedDB (`clients/web/src/core/drafts/draft-storage.ts`), keyed by `userId:pageId` with a 24-hour TTL, debounced 500 ms (5 s max flush), and cleared per user on sign-out via `clearUserDrafts`. Do not sync drafts to the server or add background IndexedDB sweep jobs. |
| B-T31 | Store `draftBaseline` as ordered `[id, version, parentBlockId]` tuples (no `sortKey`, per B-T21). When opening a page with a stored draft whose `baseline` no longer matches the loaded server blocks, explicitly notify the user that the draft is based on an older version and disallow direct restore (offering download or discard instead); never silently overwrite newer server edits. |

## Editor responsibilities

`PageEditor.tsx` connects the live editor and media controls to `use-page-editor-save.ts` for saves and conflict recovery, `use-page-editor-io.ts` for import and export, and `use-page-draft.ts` for local recovery copies.
