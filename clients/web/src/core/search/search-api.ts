import type { SearchNoteHitResponse, SearchNotesResponse } from '../api';
import { httpClient } from '../http/http-client';
import { notebookCodeHeaders } from '../notebooks/notebook-api';

export type SearchNoteHit = SearchNoteHitResponse;
export type SearchNotesResult = SearchNotesResponse;

export interface SearchNotesOptions {
  query: string;
  notebookId?: string | null;
  code?: string | null;
  limit?: number;
  signal?: AbortSignal;
}

export const searchApi = {
  search(options: SearchNotesOptions): Promise<SearchNotesResult> {
    return httpClient.get<SearchNotesResult>('/api/search', {
      params: {
        q: options.query,
        notebookId: options.notebookId ?? undefined,
        limit: options.limit,
      },
      headers: notebookCodeHeaders(options.code),
      auth: options.notebookId ? 'optional' : 'required',
      signal: options.signal,
    });
  },
};
