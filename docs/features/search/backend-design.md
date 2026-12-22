# Search — Backend design

See [product requirements](requirements.md), [page contracts](../pages/backend-design.md), and [block contracts](../blocks/backend-design.md).

## Indexing and query design

| Decision | Contract |
| --- | --- |
| S-T01 | Keep search inside PostgreSQL using `EF.Functions.ILike` backed by the existing `gin_trgm_ops` indexes on `Page.Title` and `Block.PlainText`. Do not introduce an external search engine (such as Elasticsearch or Meilisearch). |
| S-T02 | Retain `Block.PlainText` specifically to support fast body search without scanning `ContentJson`. |
| S-T03 | Order and return both title hits and block hits using `page.UpdatedAtUtc` (with `page.Id` / `block.Id` tie-breakers) rather than removed block-level timestamps (matching [B-T04](../blocks/backend-design.md#identity-and-storage)). |
| S-T04 | Escape `\`, `%`, and `_` in `SearchReadStore.BuildLikePattern` and pass `\` as the escape character to `ILike`. Cap block hits per page at `MaxBlockHitsPerPage = 2`. Filter out trashed notebooks and trashed pages in every query path. |

## Files and contracts

- `SharpNote.Application/Search/SearchNotesQuery.cs` (`DefaultLimit = 20`, `MaxLimit = 50`, `MaxQueryLength = 200`)
- `SharpNote.Application/Search/SearchNotesQueryHandler.cs` (routes notebook-scoped searches through `IPageAccessResolver.RequireReadNotebookAsync` and global searches through `ICurrentUserService.RequireAsync`)
- `SharpNote.Application/Search/SearchSnippet.cs` (builds contextual snippets around the matched term)
- `SharpNote.Infrastructure/Persistence/SearchReadStore.cs`
- `SharpNote.Host/Controllers/SearchController.cs` (`GET /api/search?q=&notebookId=&limit=`, optional `X-Notebook-Code` header)
- `SharpNote.Application/Tools/ProfileAndSearchTools.cs` (exposes search via MCP under the same handler and authorization rules)
