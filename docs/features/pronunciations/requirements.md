# Pronunciations — Requirements

## PR-01 — Shared lookup and local caching

Anyone (including anonymous readers of public notebooks) can look up word pronunciations and play pronunciation audio.

- If the word is already cached in the database as available, return it directly without calling the external dictionary API or consuming the daily lookup quota.
- If the external dictionary reports that a word does not exist, persist the `NotFound` result in the database so repeated lookups within the configured cache window do not call the external API. After that window, SharpNote can check again.
- If the external dictionary finds a new word, store its metadata and raw JSON payload in PostgreSQL and its audio file in instance R2 storage so the shared local library grows over time.
- Daily external lookup quota limits still protect against unexpected upstream usage spikes.

**Acceptance:** Look up an uncached valid word twice; only the first lookup calls the external API and increments daily usage. Look up a nonexistent word twice within the cache window; the second lookup returns not found from the database without calling the external API again. Look up a cached word anonymously; playback succeeds.
