# Pronunciations — Frontend design

See [requirements](requirements.md) and [backend contracts](backend-design.md).

## Client behavior

- Keep `clients/web/src/core/media/pronunciation-api.ts` and `WordPronunciationPopover.tsx` reading from `/api/pronunciations/{word}` and `/api/pronunciations/{word}/audio`.
- Rely on browser and Cloudflare immutable caching for pronunciation audio URLs.
