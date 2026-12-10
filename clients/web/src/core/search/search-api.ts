import type { SearchNoteHitResponse, SearchNotesResponse } from '../api';
import { httpClient } from '../http/http-client';
import { notebookCodeHeaders } from '../notebooks/notebook-api';
import type { PageKind } from '../pages/page-api';

export type SearchNoteHit = Omit<SearchNoteHitResponse, 'pageKind'> & {
  pageKind: PageKind;
};

export type SearchNotesResult = Omit<SearchNotesResponse, 'items'> & {
  items: SearchNoteHit[];
};

export interface SearchNotesOptions {
  query: string;
  notebookId?: string | null;
  code?: string | null;
  includeArchived?: boolean;
  limit?: number;
  signal?: AbortSignal;
}

export const searchApi = {
  search(options: SearchNotesOptions): Promise<SearchNotesResult> {
    return httpClient.get<SearchNotesResult>('/api/search', {
      params: {
        q: options.query,
        notebookId: options.notebookId ?? undefined,
        includeArchived: options.includeArchived ? true : undefined,
        limit: options.limit,
      },
      headers: notebookCodeHeaders(options.code),
      auth: options.notebookId ? 'optional' : 'required',
      signal: options.signal,
    });
  },
};
