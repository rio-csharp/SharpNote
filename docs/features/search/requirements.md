# Search — Requirements

## S-01 — Search scope and permissions

Users can search either within a single notebook or across their accessible notebooks.

- Searching inside a specific notebook follows that notebook's read access rules (owner, public, shared, or access code) and rejects trashed notebooks.
- Global search requires authentication and searches only active notebooks owned by or shared with the caller. It does not mix unrelated public notebooks from other users into the results.
- Trashed pages and trashed notebooks never appear in search results, including when nested branches are collapsed or moved to trash.

**Acceptance:** Verify a signed-in user's global search finds matches in owned and shared active notebooks only, excluding trashed pages and third-party public notebooks. Verify searching a specific public notebook works anonymously, and searching a trashed notebook or page yields no hits.

## S-02 — Matching and ordering

Search matches page titles and block plain text case-insensitively. Page title matches appear before block body matches. Within a page, return at most two block body hits so one long page does not crowd out other results. Order both groups by most recently updated page first.

**Acceptance:** Search for a term appearing in both a page title and multiple blocks of another page; the title hit appears first, and the multi-match page contributes at most two block hits.

## S-03 — Limits and query hygiene

Queries must contain 1–200 characters after trimming surrounding whitespace and cannot contain a NUL character. Result limits range from 1 to 50 and default to 20. Treat wildcard characters (`%`, `_`, `\`) literally rather than as pattern operators.

**Acceptance:** Search for `100%` or `foo_bar`; only literal matches are returned.
