# Blocks — Backend design

See [product requirements](requirements.md) and [page contracts](../pages/backend-design.md).

## Identity and storage

| Decision | Contract |
| --- | --- |
| B-T01 | Persist page content as discrete blocks with stable UUID identities (`Block.Id`) so local edits update only affected rows without regenerating untouched block IDs. |
| B-T03 | Retain all fifteen block types in `SharpNote.Domain/Blocks/BlockTypes.cs` (seven container types, eight leaf types) and all sixteen inline mark kinds in `Mark.cs`. |
| B-T04 | Store blocks in a single `Blocks` table with eight columns: `Id` (`uuid`), `PageId` (`uuid`), `ParentBlockId` (`uuid?`), `Type` (`varchar(32)`), `ContentJson` (`text`), `PlainText` (`text`), `SortKey` (`varchar(64) COLLATE "C"`), and `Version` (`bigint`). Omit block-level `CreatedAtUtc` and `UpdatedAtUtc`; page activity lives on `Page.UpdatedAtUtc` (and UUIDv7 `Id` already embeds creation time). Update `SearchReadStore` to order and return `page.UpdatedAtUtc` (with `block.Id` tie-breaker) instead of `block.UpdatedAtUtc`. Retain `PlainText` and its `gin_trgm_ops` index pending separate Search review. |
| B-T05 | Keep `Block.Version` (`bigint`, initialized to `1`, EF concurrency token) for B-06 rather than PostgreSQL `xmin`, so passive sibling `Rekey` writes never trigger false conflicts on untouched blocks. Increment `Version` only on an actual change to `Type`, `ContentJson`, `ParentBlockId`, or logical position; no-op updates, no-op moves, and rekeys do not increment `Version`. Advance `Page.UpdatedAtUtc` only when at least one block is inserted, deleted, or genuinely changed. |
| B-T06 | Keep `ContentJson` as `text` (not `jsonb`) so `BlockPayloadSerializer` guarantees canonical JSON and exact string comparison remains cheap for no-op detection. |
| B-T07 | Add row-local `CHECK ("ParentBlockId" IS DISTINCT FROM "Id")` in `BlockConfiguration.cs`. Keep `PageId` `ON DELETE CASCADE` and `ParentBlockId` `ON DELETE NO ACTION`. Change the sibling index to `(PageId, ParentBlockId, SortKey, Id)` for deterministic tie-breaking. |

## Operations protocol and ordering exposure

| Decision | Contract |
| --- | --- |
| B-T08 | Omit raw `sortKey` and `rekeyed` from `BlockResponse`, `ApplyBlockOpsResponse`, and MCP outputs (matching [P-T26](../pages/backend-design.md#sibling-order)). Read endpoints return blocks ordered by `(SortKey, Id)`. Clients never calculate, store, or submit sort keys. |
| B-T09 | Unify placement semantics for `insert` and `move`: `parentBlockId` identifies the container (or null for root), and `afterBlockId: null` means the first position among destination siblings. Reject empty string `""` magic values for `afterBlockId`. To append, supply the last remaining sibling ID (or null if none remain). |
| B-T10 | Require `baseVersion` (≥ 1) on every `update`, `move`, and `delete` operation to enforce B-06. Reject missing or invalid `baseVersion` with HTTP 400 (validator) and stale versions with HTTP 409 (`block_version_conflict`). |
| B-T11 | Keep the flat `BlockOpRequest` DTO for reliable OpenAPI and MCP schema generation, enforced by strict per-op validation in `ApplyBlockOpsCommandValidator`. |
| B-T12 | Retain `tempId` (non-GUID string) for referencing blocks created earlier in the same batch; the server remains the sole generator of UUIDv7 block IDs. |

## Transactions, performance, and import/export

| Decision | Contract |
| --- | --- |
| B-T13 | Serialize block writes per notebook using the existing `lockForUpdate: true` (`FOR NO KEY UPDATE`) notebook row lock inside a short transaction, matching [P-T70](../pages/backend-design.md#page-management-concurrency-and-transactions). Keep a single `ListByPageAsync` load per `ApplyBlockOps` batch and build an in-memory ordered `childrenByParent` map once before processing ops to avoid repeated full-page scans (`O(M * N)`). On any failed op, max-blocks violation, or failed save, call `unitOfWork.DiscardChanges()` before returning so uncommitted tracked mutations never linger in EF Core's change tracker. |
| B-T14 | Require `parentBlockId` explicitly on `insert` and `move` (null means root). Validate that any non-null `afterBlockId` belongs to that same `parentBlockId`; never infer `parentBlockId` from `afterBlockId`. |
| B-T15 | Validate import `mode` (`replace` or `append`) uniformly in `PageBlockImporter`; remove controller-level default normalization for Markdown only. When `replace` runs on an already-empty page with zero imported blocks, leave `Page.UpdatedAtUtc` unchanged. |
| B-T16 | Change `NativeDocument.Export` to accept ordered `IReadOnlyList<Block>` directly (matching `MarkdownBlockExporter`), eliminating dependence on `BlockResponse.SortKey` and avoiding unnecessary `JsonDocument` cloning. |

## Payload format

| Decision | Contract |
| --- | --- |
| B-T17 | Omit `"marks": []` on spans with no marks when serializing `ContentJson` and native JSON; parsers treat omitted or null `marks` as empty. Omit `table.header` when null and keep optional scalar fields (`start`, `caption`, `alt`, `title`, `subtitleUrl`) omitted when null. |
| B-T18 | Keep `table` as a rectangular 2D grid with column `alignments` (`none`, `left`, `center`, `right`) and an optional top header row only (no `rowspan`, `colspan`, or row header column) so Markdown round-trips stay clean. Keep list item type names (`bulleted-list`, `numbered-list`, `todo`) as single items; document this clearly in schemas rather than renaming stored types. |
| B-T20 | Keep the sixteen inline mark shapes as defined in `Mark.cs`: ten parameterless kinds (`bold`, `italic`, `underline`, `strike`, `code`, `kbd`, `sup`, `sub`, `math`, `pronunciation`) and six single-parameter kinds (`link`/`audio`/`audioButton` with `href`; `color`/`highlight` with `name` from the six-value `PaletteColor`; `footnoteRef` with `id`). Retain both `audio` and `audioButton` because they render distinctly. |
| B-T28 | Keep `url` on `image`, `audio`, and inline `audio`/`audioButton` marks. Site-managed media uses `/api/media/{id}` and enforces access checks through the [file storage backend contract](../storage/backend-design.md); third-party URLs remain external references. |
| B-T29 | Keep `NativeDocument.DescribeSchema()` aligned with B-T17–B-T20 (omitted empty `marks`, omitted null `table.header`, and single-item list semantics). |

## REST and MCP surface

Keep the existing endpoints under `/api/pages/{pageId}/` (`GET blocks`, `POST blocks/batch`, `GET/POST markdown`, `GET/POST native`) and the seven MCP tools (`list_page_blocks`, `export_page_markdown`, `export_page_native`, `get_native_document_schema`, `apply_block_ops`, `import_page_markdown`, `import_page_native`) under the access boundaries in B-09. REST and MCP route through the same application handlers and enforce identical rules.

`BlockResponse` exposes `id`, `parentBlockId`, `type`, `content`, and `version` (no `sortKey`, `createdAtUtc`, or `updatedAtUtc`). `ApplyBlockOpsResponse` exposes `results` (`op`, `blockId`, `tempId`, `version`) and `pageUpdatedAtUtc` (no `sortKey` or `rekeyed`).
