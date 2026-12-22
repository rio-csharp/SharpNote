import type {
  CompleteUploadRequest,
  MediaAssetResponse,
  MediaQuotaResponse,
  PresignUploadRequest,
  PresignUploadResponse,
  SignMediaUrlsRequest,
  SignMediaUrlsResponse,
  UpdateUserStorageConfigRequest,
  UserStorageConfigResponse,
} from '@core/api';
import { sessionManager } from '@core/auth/session-manager';
import { httpClient } from '@core/http/http-client';
import { getAccessCodeRevision } from '@core/notebooks/access-code-storage';
import { notebookCodeHeaders } from '@core/notebooks/notebook-api';

export type MediaKind = 'image' | 'audio' | 'subtitle';

const MEDIA_PATH_PATTERN = /^\/api\/media\/([0-9a-f-]{36})$/i;
const SIGNED_URL_TTL_MS = 45 * 60 * 1000;

let customStorageCache: { generation: number; enabled: boolean } | null = null;
const signedUrlCache = new Map<string, { url: string; expiresAt: number }>();

export function invalidateStorageConfigCache(): void {
  customStorageCache = null;
}

async function isCustomStorageEnabled(): Promise<boolean> {
  const generation = sessionManager.sessionGeneration();
  if (customStorageCache?.generation === generation) {
    return customStorageCache.enabled;
  }

  try {
    const config = await mediaApi.getStorageConfig();
    if (sessionManager.sessionGeneration() === generation) {
      customStorageCache = { generation, enabled: config.enabled };
    }
    return config.enabled;
  } catch {
    return false;
  }
}

export function extractMediaId(url: string): string | null {
  const match = MEDIA_PATH_PATTERN.exec(url.trim());
  return match?.[1] ?? null;
}

export async function resolveMediaAccess(
  url: string,
  accessCode?: string | null,
): Promise<{ url: string; restricted: boolean }> {
  const trimmed = url.trim();
  const mediaId = extractMediaId(trimmed);
  if (!mediaId) {
    return { url: trimmed, restricted: false };
  }

  const generation = sessionManager.sessionGeneration();
  const hasCode = Boolean(accessCode);
  const cacheKey = `${generation}:${hasCode ? `c${getAccessCodeRevision()}` : 'n'}:${mediaId}`;
  const cached = !hasCode ? signedUrlCache.get(cacheKey) : undefined;
  if (cached && cached.expiresAt > Date.now()) {
    return { url: cached.url, restricted: false };
  }

  const response = await mediaApi.signUrls([mediaId], accessCode);
  const signed = response.urls[mediaId];
  if (signed) {
    if (!hasCode) {
      signedUrlCache.set(cacheKey, { url: signed, expiresAt: Date.now() + SIGNED_URL_TTL_MS });
    }
    return { url: signed, restricted: false };
  }

  if (response.restrictedIds.includes(mediaId)) {
    return { url: '', restricted: true };
  }

  return { url: '', restricted: true };
}

export async function resolveMediaUrl(url: string, accessCode?: string | null): Promise<string> {
  const result = await resolveMediaAccess(url, accessCode);
  if (result.restricted || !result.url) {
    throw new Error('Restricted media');
  }
  return result.url;
}

export const mediaApi = {
  async upload(file: File, kind?: MediaKind, notebookId?: string): Promise<MediaAssetResponse> {
    if (await isCustomStorageEnabled()) {
      const presignBody: PresignUploadRequest = {
        fileName: file.name,
        contentType: file.type || null,
        sizeBytes: file.size,
        kind: kind ?? null,
      };
      const presigned = await httpClient.post<PresignUploadResponse>(
        '/api/media/presign',
        presignBody,
      );

      const putResponse = await fetch(presigned.uploadUrl, {
        method: 'PUT',
        headers: {
          'Content-Type': presigned.contentType,
        },
        body: file,
      });

      if (!putResponse.ok) {
        throw new Error(`Object storage upload failed (${putResponse.status}).`);
      }

      const completeBody: CompleteUploadRequest = {
        storageKey: presigned.storageKey,
        fileName: file.name,
        contentType: presigned.contentType,
        sizeBytes: file.size,
        kind: kind ?? null,
        notebookId: notebookId ?? null,
      };
      return httpClient.post<MediaAssetResponse>('/api/media/complete', completeBody);
    }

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

  signUrls(ids: string[], accessCode?: string | null): Promise<SignMediaUrlsResponse> {
    const body: SignMediaUrlsRequest = { ids };
    return httpClient.post<SignMediaUrlsResponse>('/api/media/sign', body, {
      headers: accessCode ? notebookCodeHeaders(accessCode) : undefined,
      auth: 'optional',
    });
  },

  quota(): Promise<MediaQuotaResponse> {
    return httpClient.get<MediaQuotaResponse>('/api/media/quota');
  },

  remove(id: string): Promise<void> {
    return httpClient.delete<void>(`/api/media/${id}`);
  },

  getStorageConfig(): Promise<UserStorageConfigResponse> {
    return httpClient.get<UserStorageConfigResponse>('/api/storage/config');
  },

  async updateStorageConfig(
    request: UpdateUserStorageConfigRequest,
  ): Promise<UserStorageConfigResponse> {
    const generation = sessionManager.sessionGeneration();
    const updated = await httpClient.put<UserStorageConfigResponse>('/api/storage/config', request);
    if (sessionManager.sessionGeneration() === generation) {
      customStorageCache = { generation, enabled: updated.enabled };
    }
    return updated;
  },

  async deleteStorageConfig(): Promise<void> {
    const generation = sessionManager.sessionGeneration();
    await httpClient.delete<void>('/api/storage/config');
    if (sessionManager.sessionGeneration() === generation) {
      customStorageCache = { generation, enabled: false };
    }
  },
};
