# Blocks — Frontend design

See [requirements](requirements.md), [backend contracts](backend-design.md), and [file storage frontend design](../storage/frontend-design.md). Use generated API types from `@core/api` after running `npm run api:types`.

## Identity and local edits

| Decision | Contract |
| --- | --- |
| B-T02 | Track blocks by their stable server IDs across editing and reordering so saving sends only incremental changes for affected blocks. |
| B-T19 | Render `footnoteRef` as a superscript reference that reveals the matching `footnote` block's content inline on click/popover instead of forcing a jump to the bottom of the page. Keep the `footnote` block editable in place and compatible with Markdown `[^id]:` syntax. |

## Diffing, ordering, and empty body

| Decision | Contract |
| --- | --- |
| B-T21 | Remove `compareSortKeys`, raw `sortKey` usage, and `rekeyed` reconciliation from `block-diff.ts`, `blocks-to-doc.ts`, `use-page-draft.ts` (`draftBaseline`), `PageEditor.tsx`, and tests. Trust the ordered array returned by the server when grouping children by `parentBlockId`, and refresh the saved baseline from the local document structure plus returned `blockId` and `version` values. |
| B-T22 | In `diffBlocksToOps`, pass `baseVersion` on every `update`, `move`, and `delete` operation (using `expectedVersions` for deferred updates). Pass explicit `parentBlockId` (or `null` for root) on `insert` and `move`. Use `afterBlockId: null` for the first sibling position; never emit empty string `""`. Generate minimal same-parent moves (`O(n log n)`) and schedule dependent inserts, moves, and deletes so every intermediate document state satisfies the backend's 10-level depth, parent, and sibling constraints. |
| B-T23 | Normalize a local document consisting solely of one empty root paragraph to an empty block list `[]` before diffing, regardless of whether the saved baseline is empty or non-empty. Clearing a page down to one empty paragraph therefore deletes the saved blocks and restores the automatic child directory ([P-01](../pages/requirements.md#empty-parent-pages)). |
| B-T24 | Handle omitted or null `marks` as `[]` in `span-adapter.ts` and block normalization (matching B-T17). Handle omitted `table.header` as no header row. |
| B-T25 | Keep both Markdown and native JSON import/export entry points in the web editor (`EditorHeaderActions.tsx` and `PageImportModal.tsx`) for B-08. |
| B-T26 | Keep `block-api.ts` aligned with generated `@core/api` request and response types; do not re-declare removed `sortKey`, `rekeyed`, or block timestamp fields. Retain local discriminated unions only where needed to narrow `type` and `content` inside the editor. |
| B-T27 | On HTTP 409 conflicts from `applyBatch`, preserve the user's unsaved view, offer a "Download draft JSON" action (flushing pending inline inputs first), and require danger-toned confirmation before discarding local edits to reload latest. Lock editing and saving while a conflict reload is in flight, restoring edit mode and keeping the draft if reload fails. Require `blocksVerified` before entering normal editing, and keep explicit 401/403/404 access rejections effective across failed retries until an authorized read succeeds. On import (`use-page-editor-io.ts`), cancel pending block queries in `onMutate` and `onSuccess` before writing imported blocks into TanStack Query cache, restart block refresh on `onError`, and keep the import modal mounted so pasted input is preserved. |

## Local drafts

| Decision | Contract |
| --- | --- |
| B-T30 | Keep unsaved editor drafts strictly local in IndexedDB (`clients/web/src/core/drafts/draft-storage.ts`), keyed by `userId:pageId` with a 24-hour TTL, debounced 500 ms (5 s max flush), and cleared per user on sign-out via `clearUserDrafts`. Do not sync drafts to the server or add background IndexedDB sweep jobs. |
| B-T31 | Store `draftBaseline` as ordered `[id, version, parentBlockId]` tuples (no `sortKey`, per B-T21). When opening a page with a stored draft whose `baseline` no longer matches the loaded server blocks, explicitly notify the user that the draft is based on an older version and disallow direct restore (offering download or discard instead); never silently overwrite newer server edits. |

## Scope note

`PageEditor.tsx` coordinates save, conflict, import/export, and media boundaries. Keep changes scoped to the contracts above without bundling unrelated editor UI refactors.
