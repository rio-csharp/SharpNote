import { createContext, useContext, useEffect, useRef, useState } from 'react';
import { useAuthStore } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
import { HttpError } from '@core/http/http-error';
import { getAccessCodeRevision } from '@core/notebooks/access-code-storage';
import { extractMediaId, mediaApi } from './media-api';

export interface EditorNotebookContextValue {
  notebookId?: string;
  accessCode?: string | null;
  registerSaveFlush?: (flush: () => void) => () => void;
  registerActiveUpload?: () => () => void;
  registerLocalDirty?: () => () => void;
}

export const EditorNotebookContext = createContext<EditorNotebookContextValue>({});

export function useEditorNotebookId(): string | undefined {
  return useContext(EditorNotebookContext).notebookId;
}

export function useEditorAccessCode(): string | null {
  return useContext(EditorNotebookContext).accessCode ?? null;
}

export function useEditorSaveFlush(enabled: boolean, flush: () => void): void {
  const { registerSaveFlush } = useContext(EditorNotebookContext);
  const flushRef = useRef(flush);

  useEffect(() => {
    flushRef.current = flush;
  });

  useEffect(() => {
    if (!enabled || !registerSaveFlush) {
      return;
    }

    return registerSaveFlush(() => flushRef.current());
  }, [enabled, registerSaveFlush]);
}

export function useEditorActiveUpload(uploading: boolean): void {
  const { registerActiveUpload } = useContext(EditorNotebookContext);

  useEffect(() => {
    if (!uploading || !registerActiveUpload) {
      return;
    }

    return registerActiveUpload();
  }, [uploading, registerActiveUpload]);
}

export function useEditorLocalDirty(dirty: boolean): void {
  const { registerLocalDirty } = useContext(EditorNotebookContext);

  useEffect(() => {
    if (!dirty || !registerLocalDirty) {
      return;
    }

    return registerLocalDirty();
  }, [dirty, registerLocalDirty]);
}

const MAX_OBJECT_URLS = 200;
let cachedGeneration = sessionManager.sessionGeneration();
const objectUrlCache = new Map<string, string>();
const inFlightCache = new Map<string, Promise<MediaAccessState>>();

function revokeAllObjectUrls(): void {
  for (const url of objectUrlCache.values()) {
    URL.revokeObjectURL(url);
  }
  objectUrlCache.clear();
  inFlightCache.clear();
}

function syncSessionGeneration(): number {
  const current = sessionManager.sessionGeneration();
  if (current !== cachedGeneration) {
    revokeAllObjectUrls();
    cachedGeneration = current;
  }
  return current;
}

useAuthStore.subscribe(() => {
  syncSessionGeneration();
});

function setCachedObjectUrl(key: string, objectUrl: string): void {
  const existing = objectUrlCache.get(key);
  if (existing && existing !== objectUrl) {
    URL.revokeObjectURL(existing);
    objectUrlCache.delete(key);
  }

  objectUrlCache.set(key, objectUrl);
  while (objectUrlCache.size > MAX_OBJECT_URLS) {
    const oldestKey = objectUrlCache.keys().next().value;
    if (oldestKey === undefined) break;
    const oldestUrl = objectUrlCache.get(oldestKey);
    objectUrlCache.delete(oldestKey);
    if (oldestUrl) {
      URL.revokeObjectURL(oldestUrl);
    }
  }
}

export interface MediaAccessState {
  url: string;
  restricted: boolean;
  failed?: boolean;
}

function resolveMediaObjectUrl(
  rawUrl: string,
  accessCode?: string | null,
): Promise<MediaAccessState> {
  const trimmed = rawUrl.trim();
  const mediaId = extractMediaId(trimmed);
  if (!mediaId) {
    return Promise.resolve({ url: trimmed, restricted: false });
  }

  const generation = syncSessionGeneration();
  const codeKey = accessCode ? `c${getAccessCodeRevision()}` : 'n';
  const cacheKey = `${generation}:${codeKey}:${mediaId}`;
  const cached = objectUrlCache.get(cacheKey);
  if (cached) {
    objectUrlCache.delete(cacheKey);
    objectUrlCache.set(cacheKey, cached);
    return Promise.resolve({ url: cached, restricted: false });
  }

  const pending = inFlightCache.get(cacheKey);
  if (pending) {
    return pending;
  }

  const promise = mediaApi
    .fetchMediaBlob(mediaId, accessCode)
    .then(
      (blob): MediaAccessState => {
        if (sessionManager.sessionGeneration() !== generation) {
          return { url: '', restricted: false };
        }
        const objectUrl = URL.createObjectURL(blob);
        setCachedObjectUrl(cacheKey, objectUrl);
        return { url: objectUrl, restricted: false };
      },
      (error): MediaAccessState => {
        const isAccessDenied =
          error instanceof HttpError &&
          (error.status === 401 || error.status === 403 || error.status === 404);
        return isAccessDenied
          ? { url: '', restricted: true }
          : { url: '', restricted: false, failed: true };
      },
    )
    .finally(() => {
      if (inFlightCache.get(cacheKey) === promise) {
        inFlightCache.delete(cacheKey);
      }
    });

  inFlightCache.set(cacheKey, promise);
  return promise;
}

export async function resolvePlayableMediaUrl(
  url: string,
  accessCode?: string | null,
): Promise<string> {
  const result = await resolveMediaObjectUrl(url, accessCode);
  if (result.restricted || !result.url) {
    throw new Error('Restricted media');
  }
  return result.url;
}

export function resetMediaUrlCacheForTest(): void {
  revokeAllObjectUrls();
  cachedGeneration = sessionManager.sessionGeneration();
}

export function useMediaAccess(rawUrl: string): MediaAccessState {
  const accessCode = useEditorAccessCode();
  useAuthStore((s) => s.sessionId);
  const generation = syncSessionGeneration();
  const codeRevision = accessCode ? getAccessCodeRevision() : 0;
  const mediaId = extractMediaId(rawUrl);
  const needsFetch = mediaId !== null;
  const [resolved, setResolved] = useState<{
    raw: string;
    generation: number;
    codeRevision: number;
    accessCode: string | null;
    url: string;
    restricted: boolean;
    failed?: boolean;
  } | null>(null);

  useEffect(() => {
    if (!needsFetch) {
      return;
    }

    let cancelled = false;
    void resolveMediaObjectUrl(rawUrl, accessCode).then((result) => {
      if (!cancelled && sessionManager.sessionGeneration() === generation) {
        setResolved({
          raw: rawUrl,
          generation,
          codeRevision,
          accessCode,
          url: result.url,
          restricted: result.restricted,
          failed: result.failed,
        });
      }
    });

    return () => {
      cancelled = true;
    };
  }, [rawUrl, accessCode, needsFetch, generation, codeRevision]);

  if (!needsFetch) {
    return { url: rawUrl, restricted: false };
  }

  if (
    resolved?.raw === rawUrl &&
    resolved.generation === generation &&
    resolved.codeRevision === codeRevision &&
    resolved.accessCode === accessCode
  ) {
    return { url: resolved.url, restricted: resolved.restricted, failed: resolved.failed };
  }

  return { url: '', restricted: false };
}

export function useMediaUrl(rawUrl: string): string {
  return useMediaAccess(rawUrl).url;
}
