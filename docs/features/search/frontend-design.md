# Search — Frontend design

See [requirements](requirements.md) and [backend contracts](backend-design.md).

## Scope and access

The modal defaults to the current notebook when available. Notebook search allows an anonymous request and sends the notebook code, if present, in `X-Notebook-Code`. Global search requires sign-in and does not use a notebook code.

## Results and freshness

- The client debounces input and passes an abort signal to the request. Enter cannot open an old result while the typed query differs from the submitted one.
- Results show notebook and page context and highlight the query in the returned text. A title hit opens the page; a body hit targets the matched block.
- Cache keys distinguish notebook and global searches. Notebook keys include the access-code version, never the plaintext code. Saves, imports and AI workspace changes invalidate both the affected notebook and global search results.
