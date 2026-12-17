import type { WordPronunciationResponse } from '@core/api';
import { httpClient } from '@core/http/http-client';

const lookupCache = new Map<string, WordPronunciationResponse>();

export const pronunciationApi = {
  async lookup(rawWord: string): Promise<WordPronunciationResponse> {
    const normalized = rawWord.trim().toLowerCase();
    const cached = lookupCache.get(normalized);
    if (cached) {
      return cached;
    }

    const result = await httpClient.get<WordPronunciationResponse>(
      `/api/pronunciations/${encodeURIComponent(normalized)}`,
      { auth: 'none' },
    );
    lookupCache.set(normalized, result);
    return result;
  },
};
