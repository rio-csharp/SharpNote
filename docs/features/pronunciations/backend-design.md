# Pronunciations — Backend design

See [requirements](requirements.md) and [file storage backend design](../storage/backend-design.md).

## Storage and caching

| Decision | Contract |
| --- | --- |
| PR-T01 | Keep `GET /api/pronunciations/{word}` and `GET /api/pronunciations/{word}/audio` anonymous-accessible. Daily quota (`PronunciationDailyUsages`) applies only when an uncached word triggers an external dictionary lookup. |
| PR-T02 | Persist both `Available` and `NotFound` outcomes in `WordPronunciations` keyed by unique `NormalizedWord` so nonexistent words are not repeatedly queried against the external API. Keep `RawPayloadJson` in PostgreSQL (global word deduplication + TOAST compression). |
| PR-T03 | Store pronunciation `.mp3` files in the instance Cloudflare R2 bucket under `pronunciations/{prefix}/{sha256}.mp3` and serve audio with `Cache-Control: public, max-age=31536000, immutable` and `ETag`. |
| PR-T04 | Trust `Status == Available` with a non-null `AudioStorageKey` on the fast path instead of calling `mediaStorage.ExistsAsync` on every lookup; only fall back to re-fetching if reading the object stream actually fails as missing. |
| PR-T05 | In-process `SemaphoreSlim` locks remain acceptable without distributed locking; occasional minor quota overshoot under multi-replica startup is preferable to adding Redis. |
