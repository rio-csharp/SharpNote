# Pronunciations — Backend design

See [requirements](requirements.md) and [file storage backend design](../storage/backend-design.md).

## Storage and caching

| Decision | Contract |
| --- | --- |
| PR-T01 | Public `GET /api/pronunciations/{word}` returns metadata, and `GET /api/pronunciations/{word}/audio` serves audio. Only external lookup attempts consume quota, including attempts to restore missing audio. |
| PR-T02 | PostgreSQL stores the provider payload (`RawPayloadJson`) and one result per unique `NormalizedWord`. `Available` entries with an audio key are reusable. `NotFound` entries suppress lookups for `NotFoundCacheDays`; upstream errors do not count as evidence that a word is absent. |
| PR-T03 | Store pronunciation `.mp3` files in the instance Cloudflare R2 bucket under `pronunciations/{prefix}/{sha256}.mp3` and serve audio with `Cache-Control: public, max-age=31536000, immutable` and `ETag`. |
| PR-T04 | Metadata reads trust the stored audio key without checking object storage. If the backend opens a missing audio object, it attempts one fresh lookup and retries the read. A second miss returns not found. |
| PR-T05 | In-process locks reduce duplicate lookups. PostgreSQL enforces the daily limit across replicas with an atomic conditional increment per UTC date. Two replicas can spend separate quota units on the same word. If they race to insert it, the loser discards its pending changes and reads the stored result rather than retrying the provider. |

## Audio delivery

The optional [Media Worker](../../deployment.md#55-media-worker) caches successful full audio responses. Range requests bypass that cache. On a miss or range request, the Worker calls `GET /api/pronunciations/{word}/audio/authorize` with its service key and reads R2 directly. The metadata response is private and not cached. A missing R2 object on this path does not trigger the backend stream retry in PR-T04.

## Tool lookups

`lookup_word_pronunciation` and `lookup_word_pronunciations` share the same resolver and quota. The batch tool accepts 1–50 distinct entries after deduplication, preserves first occurrence order and reports errors per entry. Multiple cache misses run with bounded concurrency. Definitions are included unless `includeDefinitions` is false.
