# Blocks — Backend design

See [product requirements](requirements.md) and [page contracts](../pages/backend-design.md).

## Identity and storage

| Decision | Contract |
| --- | --- |
| B-T01 | Persist page content as discrete blocks with stable UUID identities (`Block.Id`) so local edits update only affected rows without regenerating untouched block IDs. |
| B-T03 | Retain all fifteen block types in `SharpNote.Domain/Blocks/BlockTypes.cs` (seven container types, eight leaf types) and all sixteen inline mark kinds in `Mark.cs`. |
| B-T04 | Store blocks in a single `Blocks` table with eight columns: `Id` (`uuid`), `PageId` (`uuid`), `ParentBlockId` (`uuid?`), `Type` (`varchar(32)`), `ContentJson` (`text`), `PlainText` (`text`), `SortKey` (`varchar(64) COLLATE "C"`), and `Version` (`bigint`). Blocks have no `CreatedAtUtc` or `UpdatedAtUtc`. Server-generated UUIDv7 IDs encode creation time. `SearchReadStore` searches `PlainText` (indexed with `gin_trgm_ops`), returns `page.UpdatedAtUtc`, and orders block hits by that timestamp and then `block.Id`, both descending. |
| B-T05 | Keep `Block.Version` (`bigint`, initialized to `1`, EF concurrency token) for B-06 rather than PostgreSQL `xmin`, so passive sibling `Rekey` writes never trigger false conflicts on untouched blocks. Increment `Version` only on an actual change to `Type`, `ContentJson`, `ParentBlockId`, or logical position; no-op updates, no-op moves, and rekeys do not increment `Version`. Advance `Page.UpdatedAtUtc` only when at least one block is inserted, deleted, or genuinely changed. |
| B-T06 | Keep `ContentJson` as `text` (not `jsonb`) so `BlockPayloadSerializer` guarantees canonical JSON and exact string comparison remains cheap for no-op detection. |
| B-T07 | Enforce the row-local `CHECK ("ParentBlockId" IS DISTINCT FROM "Id")` in `BlockConfiguration.cs`. Keep `PageId` `ON DELETE CASCADE` and `ParentBlockId` `ON DELETE NO ACTION`. The sibling index is `(PageId, ParentBlockId, SortKey, Id)` for deterministic tie-breaking. |

## Operations protocol and ordering exposure

| Decision | Contract |
| --- | --- |
| B-T08 | Omit raw `sortKey` and `rekeyed` from `BlockResponse`, `ApplyBlockOpsResponse`, and MCP outputs (matching [P-T26](../pages/backend-design.md#sibling-order)). Read endpoints return blocks ordered by `(SortKey, Id)`. Clients never calculate, store, or submit sort keys. |
| B-T09 | For both `insert` and `move`, `parentBlockId` identifies the container (or null for root), and `afterBlockId: null` means the first position among destination siblings. Reject empty string `""` magic values for `afterBlockId`. To append, supply the last remaining sibling ID (or null if none remain). |
| B-T10 | Require `baseVersion` (≥ 1) on every `update`, `move`, and `delete` operation to enforce B-06. Reject missing or invalid `baseVersion` with HTTP 400 (validator) and stale versions with HTTP 409 (`block_version_conflict`). |
| B-T11 | Use a flat `BlockOpRequest` DTO for reliable OpenAPI and MCP schema generation, enforced by strict per-op validation in `ApplyBlockOpsCommandValidator`. A batch contains 1–500 operations. For a subtree delete, `expectedDescendants` must match every remaining descendant by `blockId` and `baseVersion` at that step, or the batch fails with a version conflict. Omit the list or send `[]` for a childless block. |
| B-T12 | An insert may supply a permanent `blockId` (a non-empty UUID). If omitted, the server allocates a UUIDv7. A duplicate ID conflicts with the existing block and rejects the batch with HTTP 409; it never updates that block or proves that an earlier request succeeded. The optional `tempId` is a non-UUID alias for later operations in this batch only. |

## Transactions, performance, and import/export

| Decision | Contract |
| --- | --- |
| B-T13 | Serialize block writes per notebook using the `lockForUpdate: true` (`FOR NO KEY UPDATE`) notebook row lock inside a short transaction, sharing the notebook lock described in [P-T70](../pages/backend-design.md#page-management-concurrency-and-transactions). Structural batches load the page once (`ListByPageAsync`) and build an ordered `childrenByParent` map to avoid repeated full-page scans (`O(M * N)`). Update-only batches use `ListUpdateTargetsAsync` to load the target blocks, whether each has children, and the total page count. On any failed op, max-blocks violation, or failed save, call `unitOfWork.DiscardChanges()` before returning so uncommitted tracked mutations never linger in EF Core's change tracker. |
| B-T14 | Clients send `parentBlockId` explicitly on `insert` and `move` (`null` means root). REST and MCP also accept omission as root for compatibility. A non-null `afterBlockId` must belong to the destination parent; it never determines that parent. |
| B-T15 | Validate import `mode` (`replace` or `append`) uniformly in `PageBlockImporter`; neither format defaults an invalid or missing REST mode to `replace` or `append`. When `replace` runs on an already-empty page with zero imported blocks, leave `Page.UpdatedAtUtc` unchanged. |
| B-T16 | `NativeDocument.Export` and `MarkdownBlockExporter` consume an ordered `IReadOnlyList<Block>` directly. Native export needs neither a sort key on `BlockResponse` nor a cloned `JsonDocument`. |

The notebook lock orders writes, while block versions determine conflicts. Waiting for another writer does not invalidate an edit to an unrelated block ([B-06](requirements.md#b-06--concurrent-editing-conflicts)).

## Payload format

| Decision | Contract |
| --- | --- |
| B-T17 | Omit `"marks": []` on spans with no marks when serializing `ContentJson` and native JSON; parsers treat omitted or null `marks` as empty. Omit `table.header` when null and keep optional scalar fields (`start`, `caption`, `alt`, `title`, `subtitleUrl`) omitted when null. |
| B-T18 | Keep `table` as a rectangular 2D grid with column `alignments` (`none`, `left`, `center`, `right`) and an optional top header row only (no `rowspan`, `colspan`, or row header column) so Markdown round-trips stay clean. In storage and schemas, each `bulleted-list`, `numbered-list`, or `todo` block represents one list item, not a whole list. |
| B-T20 | Keep the sixteen inline mark shapes as defined in `Mark.cs`: ten parameterless kinds (`bold`, `italic`, `underline`, `strike`, `code`, `kbd`, `sup`, `sub`, `math`, `pronunciation`) and six single-parameter kinds (`link`/`audio`/`audioButton` with `href`; `color`/`highlight` with `name` from the six-value `PaletteColor`; `footnoteRef` with `id`). Retain both `audio` and `audioButton` because they render distinctly. |
| B-T28 | The `image` and `audio` blocks use `url`. Inline `audio` and `audioButton` marks use `href` (B-T20). Site-managed media uses `/api/media/{id}` and enforces access checks through the [file storage backend contract](../storage/backend-design.md); third-party URLs remain external references. |
| B-T29 | Keep `NativeDocument.DescribeSchema()` aligned with B-T17, B-T18, and B-T20 (omitted empty `marks`, omitted null `table.header`, and single-item list semantics). |

## REST and MCP surface

REST exposes the endpoints under `/api/pages/{pageId}/` (`GET blocks`, `POST blocks/batch`, `GET/POST markdown`, `GET/POST native`) and MCP exposes seven tools (`list_page_blocks`, `export_page_markdown`, `export_page_native`, `get_native_document_schema`, `apply_block_ops`, `import_page_markdown`, `import_page_native`) under the access boundaries in B-09. REST and MCP route through the same application handlers and enforce identical rules.

`BlockResponse` exposes `id`, `parentBlockId`, `type`, `content`, and `version` (no `sortKey`, `createdAtUtc`, or `updatedAtUtc`). `ApplyBlockOpsResponse` exposes `results` (`op`, `blockId`, `tempId`, `version`) and `pageUpdatedAtUtc` (no `sortKey` or `rekeyed`).
