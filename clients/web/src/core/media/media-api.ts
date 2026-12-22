import type { MediaAssetResponse, MediaQuotaResponse } from '@core/api';
import { httpClient } from '@core/http/http-client';
import { notebookCodeHeaders } from '@core/notebooks/notebook-api';

export type MediaKind = 'image' | 'audio' | 'subtitle';

const MEDIA_PATH_PATTERN = /^\/api\/media\/([0-9a-f-]{36})$/i;

export function extractMediaId(url: string): string | null {
  const match = MEDIA_PATH_PATTERN.exec(url.trim());
  return match?.[1] ?? null;
}

export const mediaApi = {
  upload(file: File, kind?: MediaKind, notebookId?: string): Promise<MediaAssetResponse> {
    const form = new FormData();
    form.append('file', file);
    if (kind) {
      form.append('kind', kind);
    }
    if (notebookId) {
      form.append('notebookId', notebookId);
    }

    return httpClient.post<MediaAssetResponse>('/api/media', form);
  },

  quota(): Promise<MediaQuotaResponse> {
    return httpClient.get<MediaQuotaResponse>('/api/media/quota');
  },

  remove(id: string): Promise<void> {
    return httpClient.delete<void>(`/api/media/${id}`);
  },

  fetchMediaBlob(id: string, accessCode?: string | null, signal?: AbortSignal): Promise<Blob> {
    return httpClient.getBlob(`/api/media/${id}`, {
      headers: accessCode ? notebookCodeHeaders(accessCode) : undefined,
      auth: 'optional',
      signal,
    });
  },
};
