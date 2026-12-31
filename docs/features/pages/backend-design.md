# Pages & Hierarchy — Backend design

See [product requirements](requirements.md) and [notebook access and activity](../notebooks/backend-design.md).

## Domain model and storage

| Decision | Contract |
| --- | --- |
| P-T01 | `SharpNote.Domain/Pages/Page.cs` represents both content and hierarchy. The eleven fields below include a shared string ordering key (P-T21–31), with no page kind or archive flag. |
| P-T02 | Keep `TrashedRootId` as the group identifier for a single trash operation. Select members by notebook ID and trash root ID without walking the tree or matching timestamps. |
| P-T03 | On trash, set only the selected subtree root's `ParentId` to null. Keep all internal parent links and relative sibling order. Restore the root at the end of the notebook's top level; never look up its former location. |
| P-T04 | Mark every active member of the selected subtree with the same `TrashedAtUtc` and the selected root's ID. The root identifies itself. Previously trashed entries remain independent. Clear both markers on every member when restoring. Apply each group operation atomically. |
| P-T05 | Use the same `Pages` table for active and trashed pages. No separate trash table or stored former position. |
| P-T06 | `Icon` is nullable text. Apply the same single-emoji validation as notebooks, including multi-code-point sequences. |
| P-T07 | Compute `IsTrashed` from `TrashedAtUtc is not null` and `IsTrashRoot` from `IsTrashed && TrashedRootId == Id`. Neither is a stored flag. |

### Pages

| Field | Storage | Meaning |
| --- | --- | --- |
| `Id` | uuid | Page identity inherited from `Entity`. |
| `NotebookId` | uuid | Owning notebook. |
| `ParentId` | uuid, nullable | Immediate parent; null at the top of either an active or a trashed tree. |
| `Title` | varchar(200) | Trimmed, nonblank, not unique. |
| `Icon` | text, nullable | Optional emoji independent of the title. |
| `Slug` | varchar(80) | Address unique within the notebook, including trash. |
| `SortKey` | `varchar(64) COLLATE "C"` | Position among siblings. |
| `CreatedAtUtc` | timestamptz | Immutable creation time. |
| `UpdatedAtUtc` | timestamptz | Page-local update time, not propagated to the notebook. |
| `TrashedAtUtc` | timestamptz, nullable | Null on active pages. Determines exclusion from active reads and notebook activity. |
| `TrashedRootId` | uuid, nullable | Null on active pages; otherwise the ID of this entry's root. |

## Relational integrity

Configure these rules in `SharpNote.Infrastructure/Persistence/Configurations/PageConfiguration.cs`.

| Decision | Contract |
| --- | --- |
| P-T08 | `NotebookId` references `Notebooks.Id` with `ON DELETE CASCADE`. Permanent notebook deletion removes active and trashed pages. The existing page-to-block cascade removes their blocks. Physical media cleanup is separate. |
| P-T09 | Nullable `ParentId` references `Pages.Id` with `ON DELETE NO ACTION`. Do not cascade subtree deletion or implicitly reparent surviving children. Explicitly remove the selected trash group in a way that satisfies the self-reference. |
| P-T10 | Validate in the application that the parent is active, belongs to the same notebook and does not create a cycle or exceed the depth limit. The single-column foreign key guarantees existence only. Do not add a composite alternate key for this relationship. |
| P-T11 | `TrashedRootId` is an indexed group identifier, not a foreign key. Scope lookups to the notebook and verify the selected root before acting on the group. The application enforces cross-row group membership. |
| P-T12 | Use the three row-local checks below. No triggers or recursive checks. |
| P-T13 | A unique index on `(NotebookId, Slug)` covers active and trashed pages. Titles are not unique. |

```sql
CHECK ("ParentId" IS DISTINCT FROM "Id")
CHECK (("TrashedAtUtc" IS NULL) = ("TrashedRootId" IS NULL))
CHECK ("TrashedRootId" IS NULL OR (("TrashedRootId" = "Id") = ("ParentId" IS NULL)))
```

## Page indexes

The seven indexes include the primary key. Column order is significant.

| Decision | Index | Purpose |
| --- | --- | --- |
| P-T14 | Primary key `(Id)` | Application-generated UUID v7. |
| P-T15 | Unique `(NotebookId, Slug)` | Address lookup and P-T13 uniqueness, including trash. |
| P-T16 | `(ParentId, NotebookId, SortKey, Id)` | Support parent reference checks across active and trashed pages and ordered sibling queries. Use ID to break ties. |
| P-T17 | `(NotebookId, TrashedAtUtc DESC, Id DESC) WHERE "TrashedAtUtc" IS NOT NULL AND "TrashedRootId" = "Id"` | List and count trash roots only. |
| P-T18 | `(TrashedRootId) WHERE "TrashedRootId" IS NOT NULL` | Load a specific trash group. Always constrain the query by notebook as well. |
| P-T19 | GIN `(Title gin_trgm_ops)` | Supports [title search](../search/backend-design.md#indexing-and-query-design). Long-term index retention remains open. |
| P-T20 | `(NotebookId, UpdatedAtUtc DESC) WHERE "TrashedAtUtc" IS NULL` | Latest active page lookup for NB-T46. Use one shared index. |

The parent-first index orders siblings under one parent, not the entire notebook.

## Sibling order

| Decision | Contract |
| --- | --- |
| P-T21 | Use the shared string-based `SortKeys.KeyForInsert` in `SharpNote.Domain/Primitives/SortKeys.cs` for page positions. |
| P-T22 | Keep `Page.SortKey` as a required string of at most 64 characters. |
| P-T23 | Use PostgreSQL `COLLATE "C"` and ordinal comparison of the ASCII keys in memory. Order siblings by `SortKey`, then `Id`. |
| P-T24 | Keep `Page` implementing `ISortable`. |
| P-T25 | Express placement with `parentId` and `afterPageId`. A null parent denotes the notebook root. Validate a supplied predecessor against the destination siblings, excluding the moving page. |
| P-T26 | Page APIs and MCP expose ordered results, not raw sort keys. Clients do not calculate, submit or re-sort by these keys. |
| P-T27 | Keep the shared rebalance threshold at 48 characters, not a deployment setting. |
| P-T28 | Rebalance only active siblings in the destination group. Keep the other branches, trash entries and descendants' internal order untouched. |
| P-T29 | Rekeying an existing sibling for spacing alone must not advance its `UpdatedAtUtc`. |
| P-T30 | Compare the current parent and actual immediate predecessor with the requested position before allocating a key. If unchanged, succeed without rekeying, writing or updating timestamps. This holds even if a newly calculated key would differ from the stored key. |
| P-T31 | Pages and blocks share key allocation, but each feature defines its own sibling groups. |

## Reading the page tree

| Decision | Contract |
| --- | --- |
| P-T32 | After notebook read authorization, load all active page metadata for that notebook in one tree query. Do not fetch bodies, blocks or trash. Expand and collapse branches locally without fetching individual levels. |
| P-T33 | In `PageReadStore`, use an untracked projection to `PageTreeItem(Id, ParentId, Title, Icon, Slug)` rather than materializing domain entities. Filter by notebook and null trash time. Order by `SortKey`, then `Id`, before projecting. |
| P-T34 | `GetNotebookPageTreeQueryHandler` returns the complete ordered tree as nested JSON. The server assembles it once per request. |
| P-T35 | Each `PageTreeNodeResponse` contains only `id`, `parentId`, `title`, `icon`, `slug` and `children`. Keep parent IDs for navigation and placement. Return empty arrays for leaves and for an empty notebook. |
| P-T36 | In `PageTreeBuilder.Build`, group projected rows by parent in a lookup and recursively assemble the ordered roots and descendants. Preserve sibling order. Construction after the query takes linear time and space for a valid tree of at most ten levels. Equal keys use the ID tie-breaker within each sibling group independently. |
| P-T37 | Recheck access on every request. No cross-request server tree cache or tree version. Use the existing TanStack Query cache on the web, isolated by access context. |

**Performance acceptance:** Measure query time, serialization time, response size and browser rendering with representative 1,000- and 10,000-page trees. Use those measurements rather than assuming a size threshold.

## Local hierarchy queries for writes

| Decision | Contract |
| --- | --- |
| P-T38 | Enforce `Page.MaxDepth = 10`. The root level is one. |
| P-T39 | For child creation, load the active ancestor chain including the proposed parent. Require a complete chain to an active root in the same notebook. Reject a missing parent or a chain already ten levels deep. Root creation needs no ancestor lookup. |
| P-T40 | For a change of parent to another page, reject the move if the target parent's chain contains the moving page, including a direct self-reference. Reuse that chain for depth. |
| P-T41 | Require target parent depth plus moving active subtree height to be at most ten. A leaf has height one. Query only the height, not the full entities, for this check. |
| P-T42 | Same-parent reordering and moves to the notebook root require neither ancestor nor subtree-height queries. Inspect the ordered destination siblings for placement and any necessary rebalancing. |
| P-T43 | Trash loads only the selected active subtree, including its root, as tracked pages. Preserve separate trash entries. |
| P-T44 | Restore loads the selected trash group and active root siblings for append placement. No lookup of the former parent. |
| P-T45 | Permanent page deletion loads only the verified trash group for that notebook. |
| P-T46 | `IPageRepository` exposes `GetAncestorChainAsync`, `GetSubtreeHeightAsync` and `ListActiveSubtreeAsync`. Infrastructure uses parameterized PostgreSQL recursive CTEs scoped to active rows of the same notebook in both the anchor and recursive steps. A broken chain, cycle or traversal beyond level ten aborts the operation without returning a partial hierarchy or writing any changes. |
| P-T47 | Commands query only the relationships needed for the operation. |
| P-T48 | Do not persist depth or synchronize derived depth across descendants. |
| P-T49 | Reserve full-tree queries for reads that need a complete directory. Ordinary writes do not load unrelated branches. A selected subtree can itself contain the entire notebook. |

### Repository and tree builder contracts

| Decision | Contract |
| --- | --- |
| P-T50 | `GetAncestorChainAsync` returns `IReadOnlyList<Guid>` including the requested page. An unavailable starting page yields an empty list. Count determines depth and membership detects cycles on moves. A broken or cyclic chain is an integrity failure, not an empty result. |
| P-T51 | `GetSubtreeHeightAsync` returns an `int` for an existing active subtree, counting a leaf as one. Compute the maximum in PostgreSQL; the application compares it with the target depth. Do not treat a missing root as a valid zero-height subtree. |
| P-T52 | `ListActiveSubtreeAsync` returns `IReadOnlyList<Page>` tracked for domain updates. Include all mapped columns, including the `xmin` concurrency token. |
| P-T53 | `SharpNote.Infrastructure/Persistence/PageRepository.Hierarchy.cs` implements the three traversals as part of `PageRepository`. |
| P-T54 | `Pages/Shared/PageTreeBuilder.cs` assembles read results. Writes do not construct an in-memory tree. |
| P-T55 | Each traversal takes notebook ID, page ID and cancellation token. Sibling and trash group reads remain separate. `IPageReadStore.ListTreeItemsAsync` supplies the full tree projection. |
| P-T56 | Bound recursion using `Page.MaxDepth`. Detect overflow rather than silently truncating a subtree. Verify that ancestor traversal reaches an active root. Abort and log integrity failures for malformed stored chains, cycles or excessive depth; never apply partial writes. Distinguish invalid stored data from a valid tree and an invalid user move. |

## Slug generation

| Decision | Contract |
| --- | --- |
| P-T57 | Share normalization, validation, title conversion and random suffix generation in `SharpNote.Domain/Primitives/Slug.cs`. Keep `PageSlug` and `NotebookSlug` as the respective domain entry points. |
| P-T58 | Trim and lowercase explicit slugs, then validate ASCII letters and digits separated by single hyphens. For automatic slugs, decompose accented Latin characters, skip nonspacing marks and collapse separators. If no usable text remains, use `page-` or `nb-` plus eight random lowercase ASCII letters or digits. On collision append a hyphen and six random characters to the original base, truncating the base and trimming trailing hyphens first. Respect the 80-character page limit and 60-character notebook limit. |
| P-T59 | `CreatePageCommandHandler` coordinates slug allocation within the creation transaction. The validator checks input syntax, not availability. |
| P-T60 | Allow at most five attempts for automatically generated addresses. Retry only a uniqueness violation naming `IX_Pages_NotebookId_Slug`, with a fresh suffix and valid transaction and change-tracker state. For both generated and custom slugs, a missing or unrecognized constraint name means a concurrency conflict: discard pending changes and do not retry. Report `page_slug_taken` on exhaustion or an active-page collision and `page_slug_taken_in_trash` when a trashed page reserves the requested slug. Clients distinguish these conflicts by code, not by message text. Never rewrite conflicting custom addresses. |
| P-T61 | Keep `SlugExistsAsync` for expected collisions in the notebook, including trashed pages. The database unique index remains authoritative under concurrent writes. |
| P-T62 | Keep uniqueness scope, error mapping and transactional retries in each feature. No generic allocation service. |

## Page timestamps

| Decision | Contract |
| --- | --- |
| P-T63 | Initialize `CreatedAtUtc` and `UpdatedAtUtc` to the same instant. Creation time is immutable. Update time represents the last actual change to the page's own title, icon, slug or body, not any database write. |
| P-T64 | Moving, reordering and passive rekeying preserve page update times. A change to the order of content within the page is a body edit, not a page move. |
| P-T65 | Creating, moving or editing a child does not advance any parent's timestamps. Do not write the notebook row. Notebook activity is projected as specified in NB-T39–48. |
| P-T66 | Trash and restore preserve both timestamps on every member, including the detached or restored root. Set or clear the trash markers independently. Restoring a page can bring its historical edit time back into the activity calculation. |
| P-T67 | Actual body edits and imports, including MCP writes, update the affected page in the same transaction. Reads, no-op saves, local drafts and failed operations do not advance persisted timestamps. |
| P-T68 | Use `Page.MarkContentChanged(now)` for explicit body-change notification. Domain methods maintain timestamps for actual metadata edits. No separate action timestamps, triggers, interceptors, events or background synchronization. |
| P-T69 | Obtain one UTC instant from `TimeProvider.GetUtcNow()` after acquiring required locks. Reuse it within the operation and never regress an existing update time. |

## Page management concurrency and transactions

| Decision | Contract |
| --- | --- |
| P-T70 | Serialize page management writes within each notebook using the existing `lockForUpdate: true` path and PostgreSQL `FOR NO KEY UPDATE` on the owning notebook row. Apply to creation, title/icon/slug changes, moves, reorder, trash, restore and permanent deletion across all permitted entry points. No additional lock mode or distributed lock. This protocol does not define block editing concurrency. |
| P-T71 | Map PostgreSQL `xmin` as the EF Core concurrency token for existing page rows, including passive rekeys. Do not add a business version column. The notebook lock coordinates cooperating writers; it does not lock every page row. |
| P-T72 | Do not expose a client version for page management. Change only the requested metadata fields. A later submission to the same field can overwrite a change committed before the handler loads the row; this is not detected by `xmin`. |
| P-T73 | Use a short explicit transaction. Perform input checks before acquiring locks. Under the notebook lock, recheck ownership and notebook lifecycle, load current page state, validate hierarchy and placement, then save and commit atomically. No external network calls or user interaction inside the transaction. |
| P-T74 | Lock the notebook before modifying pages or locking dependent records. An initial read of a page's immutable notebook ID is for location only; it does not authorize the operation. Recheck the page after acquiring the notebook lock. |
| P-T75 | Ordinary page reads do not request row locks. Validate read access and lifecycle on every request. |
| P-T76 | Roll back detected write conflicts and return HTTP 409. Do not silently overwrite, merge or auto-retry a conflicting edit. P-T60's bounded retry for an automatically generated slug collision is not a retry of a concurrency conflict. |

The notebook lock orders competing moves, sibling inserts, child creation versus ancestor trash, notebook trash versus metadata edits, and restore versus deletion. Each writer validates against the preceding committed state. For example, if A moves under B, a concurrent move of B under A cannot also succeed. A child created before its ancestor is trashed joins that trash entry; it cannot remain active under a trashed parent. Different notebooks do not share an application-wide lock.

## REST contracts

`SharpNote.Host/Controllers/PagesController.cs` binds the following routes relative to `/api`. JSON uses camel case. Tree and detail reads allow anonymous requests subject to notebook access, including the optional `X-Notebook-Code` header. Trash metadata and writes require an authenticated owner. Permanent deletion additionally requires a first-party client.

| Decision | Contract |
| --- | --- |
| P-T77 | Creation requires a title. Allow optional parent, emoji, custom slug and predecessor. Web inline creation takes only the title from the user and supplies the relevant parent. |
| P-T78 | Separate PUT operations change only the specified field. A rename from a stale view preserves a newer icon. `{"icon":null}` clears it; `{}` is invalid. |
| P-T79 | `PageResponse` contains exactly `id`, `notebookId`, `parentId`, `title`, `icon`, `slug`, `createdAtUtc` and `updatedAtUtc`. Parent and icon may be null. No body, sort key, access flags or version. |
| P-T80 | Return the saved page on create (201), field updates, moves and restores (200). Return 204 without a body on trash or permanent deletion. |
| P-T81 | `TrashedPageResponse` contains `id`, `notebookId`, `title`, `icon`, `slug`, `descendantCount` and `trashedAtUtc`. Count members of the same notebook and trash group excluding its root, including all nested levels. Compute in the list query, not per entry or as stored state. |
| P-T82 | Support ID and URL detail reads with identical authorization, lifecycle and response semantics. |

| Method and path | Input | Success |
| --- | --- | --- |
| GET `/notebooks/{notebookId}/tree` | — | 200 `PageTreeNodeResponse[]` |
| GET `/pages/{id}` | — | 200 `PageResponse` |
| GET `/notebooks/by-url/{userName}/{notebookSlug}/pages/{pageSlug}` | — | 200 `PageResponse` |
| GET `/notebooks/{notebookId}/pages/trash` | Query: `page`, `pageSize` | 200 `PagedResponse<TrashedPageResponse>` |
| POST `/notebooks/{notebookId}/pages` | `{ title, parentId?, icon?, slug?, afterPageId? }` | 201 `PageResponse` |
| PUT `/pages/{id}/title` | `{ title }` | 200 `PageResponse` |
| PUT `/pages/{id}/icon` | `{ icon }` (string or null) | 200 `PageResponse` |
| PUT `/pages/{id}/slug` | `{ slug }` | 200 `PageResponse` |
| POST `/pages/{id}/move` | `{ parentId, afterPageId }` | 200 `PageResponse` |
| POST `/pages/{id}/trash` | — | 204 |
| POST `/pages/{id}/restore` | — | 200 `PageResponse` |
| DELETE `/pages/{id}` | Required query: `expectedTrashedAtUtc` from the selected trash entry | 204 |

**Permanent deletion precondition:** Pass the exact UTC timestamp from the trash list, preserving database precision. Missing or malformed values return 400. Within the P-T73 transaction, after first-party and ownership checks, reload the selected entry under the notebook lock. Require a trashed root and compare its current `TrashedAtUtc` with the supplied instant before removing any member. A different instant returns 409 without deleting anything. Preserve 404 for absent or inaccessible pages. Never retry against a newer entry automatically. This precondition applies only to permanent page deletion, not ordinary page edits.

## Application structure and placement

| Decision | Contract |
| --- | --- |
| P-T83 | `SharpNote.Application/Pages/` groups commands and handlers by use case in separate files. `ChangePageTitle/`, `ChangePageIcon/` and `ChangePageSlug/` handle independent edits. `Abstractions/` contains the repository and resolver interfaces and `PageTreeItem`. `Shared/` contains the tree builder. Response records and errors live at the feature root. |
| P-T84 | Validators use the domain title, slug and shared emoji rules directly. |
| P-T85 | Keep `IPageAccessResolver` and `PageAccessResolver` for resource lookup, notebook authorization, lifecycle checks and lock coordination. Handlers own placement and operation-specific checks. |
| P-T86 | `RequireWritePageAsync` returns a `PageWriteGrant` pairing the tracked `Page` with its `NotebookGrant`. This keeps the notebook authorization context available to callers. |
| P-T87 | Creation defaults an omitted or null parent to the root and an omitted or null predecessor to append. Move requires both properties, each nullable: null `parentId` means root; null `afterPageId` means first. A non-null predecessor means immediately after that active destination sibling. To append on move, supply the last remaining sibling's ID or null if none remain. Omitting either move property or supplying an invalid predecessor leaves the tree unchanged. |
| P-T88 | Keep transaction and handler flow explicit. Reuse the unit of work, resolver, repository and save helpers without a new handler base class or execution framework. |
| P-T89 | Bind required properties at the transport boundary. Use validators for actual input rules, not database lookups. Check current state and relationships under the transaction. Keep entity invariants in the domain. |

## MCP page tools

| Decision | Contract |
| --- | --- |
| P-T90 | Expose exactly eleven page tools through `SharpNote.Application/Tools/PageTools.cs`. Read: `get_notebook_page_tree`, `get_page`, `get_page_by_url`, `list_trashed_pages`. Write: `create_page`, `change_page_title`, `change_page_icon`, `change_page_slug`, `move_page`, `trash_page`, `restore_page`. Trash listing and all writes additionally require notebook ownership. |
| P-T91 | Create accepts an optional icon and no kind. Use separate title and icon tools, not a combined update tool. Match REST field semantics, including explicit null to clear the icon and required nullable move arguments. |
| P-T92 | Write permits same-notebook moves, trash and restore. Mark `trash_page` as destructive. The annotation is a client hint, not an authorization check. |
| P-T93 | Do not advertise or dispatch `delete_page` or any equivalent permanent deletion, even with Manage. |
| P-T94 | Enforce tool scope and route requests through the same application handlers as REST. Do not duplicate resource authorization, hierarchy checks or mutation logic. Read alone cannot mutate. Write allows an owner to trash and restore a branch, not to modify another owner’s notebook. |

## Error and retry behavior

| Decision | Contract |
| --- | --- |
| P-T95 | Use existing ProblemDetails and stable error codes: 400 for invalid input, 401 for missing required authentication, 404 for unavailable resources, 409 for slug, cycle, depth, owner-visible lifecycle or concurrency conflicts. |
| P-T96 | Return a generic 404 for missing or unauthorized pages and reads of trashed content. Disclose lifecycle conflicts only after ownership is verified. |
| P-T97 | Repeating identical field edits or moves succeeds without writes. Repeated trash returns 204. Restoring an already active page returns 200 with the current page without repositioning it. Permanent deletion of an absent page returns 404. |
| P-T98 | Let clients distinguish a network failure from a missing page. Retain user input on errors, revert failed moves and refresh authoritative state on conflicts without silently overwriting edits. Use existing localized errors. |

## Integration boundaries

Page consumers use a single active page type. Block reads, edits, imports and exports depend on the applicable access and lifecycle checks, not a document kind or archive flag. Search projections, filters, tool schemas and generated API contracts expose no page kind or archive state. Search must exclude trashed pages and pages in unavailable notebooks. A parent with children supports the same editing, import, export and search operations as a leaf. Restoration preserves its page ID.

## Trash group example

Given A → B → C and another child D under B, trashing C before B creates two detached roots. D retains B as its parent and belongs to B’s trash group. Neither group is readable. Restoring B clears the markers on B and D only. Permanently deleting B instead removes B and D but leaves C independently restorable.
