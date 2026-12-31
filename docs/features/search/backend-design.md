# Search — Backend design

See [product requirements](requirements.md), [page contracts](../pages/backend-design.md), and [block contracts](../blocks/backend-design.md).

## Indexing and query design

| Decision | Contract |
| --- | --- |
| S-T01 | PostgreSQL performs case-insensitive substring matching with `ILIKE` and `gin_trgm_ops` indexes on `Page.Title` and `Block.PlainText`. No external search service is required. |
| S-T02 | `Block.PlainText` provides searchable text without scanning `ContentJson` at query time. |
| S-T03 | Title hits take priority. Body hits fill the remaining slots. Each group sorts by `Page.UpdatedAtUtc` descending, then by descending page ID for titles or block ID for body hits. |
| S-T04 | The query escapes `\`, `%` and `_` before adding substring wildcards. At most two matching blocks per page are eligible. Both queries exclude trashed notebooks and pages. |

## Entry points and access

`GET /api/search?q=…&notebookId=…&limit=…` and the `search_notes` tool use the same `SearchNotesQuery` handler. Only the query text is required. The [query limits](requirements.md#s-03--limits-and-query-hygiene) apply to both.

- With `notebookId`, the handler checks notebook read access before searching. HTTP supplies an optional `X-Notebook-Code` header; the tool accepts `accessCode`.
- Without `notebookId`, the caller must sign in. Only owned notebooks and direct shares are eligible. Public visibility or an access code alone does not add a notebook to global results.

Each result includes notebook and page context and a snippet around the match. A body hit also identifies the block and its type.
