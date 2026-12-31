# Blocks — Requirements

## B-01 — Stable block identities and local edits

A page's body consists of ordered blocks, each with a stable identity. Editing a page modifies only the affected blocks rather than replacing unaffected content. Existing block identities remain stable across edits and moves within the page.

**Acceptance:** Edit one paragraph in a multi-block page. Only the changed block is updated; untouched blocks keep their identities.

## B-02 — Supported block types and inline marks

Pages support all fifteen block types:

- **Container blocks** (may hold child blocks): `quote`, `callout`, `toggle`, `bulleted-list`, `numbered-list`, `todo`, `footnote`.
- **Leaf blocks** (no child blocks): `paragraph`, `heading`, `code`, `divider`, `table`, `image`, `audio`, `math`.

Inline text supports sixteen marks: `bold`, `italic`, `underline`, `strike`, `code`, `kbd`, `sup`, `sub`, `math`, `link`, `color`, `highlight`, `footnoteRef`, `pronunciation`, `audio`, `audioButton`.

## B-03 — Nesting and size limits

Only the seven container block types in B-02 may hold child blocks. A container with existing children cannot be changed directly into a leaf block; its children must be moved out or removed first.

A page supports up to ten levels of nested blocks (root blocks are level one), up to 5,000 blocks per page, and up to 65,536 characters of content per block. Operations that would violate any rule or limit are rejected without partial changes or silent truncation.

**Acceptance:** Adding a child to a paragraph fails. Changing a non-empty quote into a paragraph fails while preserving its children. Creating or moving a subtree that would place a block at level eleven fails without changing the page.

## B-04 — Block order and moving

Root blocks and the children under each container have a single manual order visible identically to all readers. Moving a block works only within the same page: reordering among siblings, moving into a container block, or moving back to the top level. Cross-page block moves are outside scope.

Moving a block preserves its identity and its descendants' identities and internal order. Reject moves into the block itself or any descendant, into a leaf block, or that would exceed ten levels, without applying partial changes. Moving a block to its current position has no effect.

**Acceptance:** Move a toggle containing two paragraphs to the top level and reorder it above another block; identities and child order stay intact. Attempt to move a container into its own child or into a paragraph; the page remains unchanged.

## B-05 — Atomic batch edits and block deletion

A batch of local edits (insert, update, move, delete) applies atomically: either every operation succeeds or none take effect. Later operations in the same batch may reference blocks created earlier in that batch, or rely on earlier moves and deletions (such as moving children out before converting a container to a leaf block).

Deleting a block permanently removes it and all of its descendants from the page. There is no block-level trash. Deleting a block that was already removed as part of an ancestor's deletion earlier in the same batch succeeds as a no-op when its expected version matches.

**Acceptance:** Submit a batch where the first operation inserts a paragraph and the second fails validation; the page remains unchanged. Delete a toggle with two children; the toggle and both children are removed. Delete a parent and one of its children in the same batch; both succeed without error.

## B-06 — Concurrent editing conflicts

Concurrent edits to independent blocks on the same page must not cause false version conflicts or overwrite unrelated changes. Both saves can succeed even if one waits for the other to commit.

Concurrent edits to the same block — updating, moving, or deleting a block that has changed since the caller loaded it — must never silently overwrite or discard the newer change. Reject the conflicting batch as a whole, leave the page unchanged, and inform the user so they can refresh and retry. A no-op edit or move does not create a conflict for other editors.

**Acceptance:** Open a page in two sessions. Session A updates block 1 and session B updates block 2; both succeed. In a second test, session A updates block 1 while session B attempts to update, move, or delete block 1 from the stale state; session B is rejected without overwriting session A's change.

## B-07 — Empty page body

The [automatic child directory (P-01)](../pages/requirements.md#empty-parent-pages) treats a page as empty only when it has zero saved blocks. Clearing a page's content down to a single empty root paragraph removes that paragraph rather than saving an empty placeholder. Any other saved block — including a divider, image, table, code block, or non-empty paragraph — counts as body content.

**Acceptance:** On an empty parent page with children, open it without typing; zero blocks are saved and the child directory remains visible. Write a paragraph, save, then clear all text down to an empty editor and save; the page returns to zero blocks and the child directory reappears.

## B-08 — Import and export (Markdown and native JSON)

Pages support export and import (`replace` or `append`) in both Markdown and SharpNote native JSON, including on the web client.

- **Native JSON** is lossless and round-trip reversible for all fifteen block types, all sixteen inline marks, and nesting.
- **Markdown** remains clean, standard-oriented Markdown and is round-trip reversible for the structures and marks representable in Markdown. It does not guarantee preservation of `color`, `highlight`, `pronunciation`, inline `audio`, or audio-block metadata (`subtitleUrl`, `caption`).
- `replace` imports rebuild all blocks on the page and do not preserve existing block identities; routine editing uses B-01 local edits. `append` adds imported blocks at the end without modifying existing blocks or their identities.
- Import and export preserve media text, structure, and existing URL references within the limits of each format. They do not guarantee recovery of the underlying audio or image files.

**Acceptance:** Export a page containing all supported blocks and marks as native JSON and re-import it with `replace`; the resulting content matches losslessly. Export and re-import standard Markdown structures; structure and supported marks round-trip equivalently. Export and re-import a page with `color` or `pronunciation` marks via Markdown; the rest of the document remains intact without claiming preservation of those marks.

## B-09 — Access boundaries and MCP capabilities

Reading blocks and exporting Markdown or native JSON follow the page's notebook read access rules (owner, public, shared, or access code) and reject trashed pages and notebooks. Writing blocks and importing Markdown or native JSON require the notebook owner and an active page.

Web, REST, and MCP clients follow the same B-01–B-08 rules, including nesting limits and concurrent-edit conflict rejection. MCP exposes read tools (listing blocks, exporting Markdown, exporting native JSON, reading the native schema) under Read scope and write tools (applying block operations, importing Markdown, importing native JSON) under Write scope. Block deletion is ordinary page-content editing and is permitted for owners via MCP Write scope.

**Acceptance:** Verify a reader can export Markdown and native JSON on a public page but cannot mutate blocks or import. Verify an MCP Read token can list and export blocks but cannot call write tools. Verify an MCP Write token cannot mutate another owner's notebook or a trashed page, and hits conflict rejection on stale block edits.
