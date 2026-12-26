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
const MAX_MEDIA_CACHE_BYTES = 64 * 1024 * 1024;
const MAX_IDLE_MEDIA_BYTES = 8 * 1024 * 1024;

interface MediaEntry {
  result: Promise<MediaAccessState>;
  references: number;
  url: string;
  size: number;
}

interface MediaLease {
  result: Promise<MediaAccessState>;
  release: () => void;
}

let cachedGeneration = sessionManager.sessionGeneration();
const mediaCache = new Map<string, MediaEntry>();
const idleKeys = new Set<string>();
let cachedBytes = 0;

function revokeAllObjectUrls(): void {
  for (const entry of mediaCache.values()) {
    if (entry.url) URL.revokeObjectURL(entry.url);
  }
  mediaCache.clear();
  idleKeys.clear();
  cachedBytes = 0;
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

function evict(key: string, entry: MediaEntry): void {
  idleKeys.delete(key);
  mediaCache.delete(key);
  cachedBytes -= entry.size;
  URL.revokeObjectURL(entry.url);
}

function trimCache(): void {
  for (const key of idleKeys) {
    if (mediaCache.size <= MAX_OBJECT_URLS && cachedBytes <= MAX_MEDIA_CACHE_BYTES) break;
    evict(key, mediaCache.get(key)!);
  }
}

export interface MediaAccessState {
  url: string;
  restricted: boolean;
  failed?: boolean;
}

function fetchEntry(
  key: string,
  mediaId: string,
  generation: number,
  accessCode?: string | null,
): MediaEntry {
  const result = mediaApi
    .fetchMediaBlob(mediaId, accessCode)
    .then((blob): MediaAccessState => {
      if (mediaCache.get(key) !== entry || sessionManager.sessionGeneration() !== generation) {
        return { url: '', restricted: false };
      }
      if (!entry.references) {
        mediaCache.delete(key);
        return { url: '', restricted: false };
      }
      entry.url = URL.createObjectURL(blob);
      entry.size = blob.size;
      cachedBytes += blob.size;
      trimCache();
      return { url: entry.url, restricted: false };
    })
    .catch((error): MediaAccessState => {
      if (mediaCache.get(key) === entry) mediaCache.delete(key);
      const isAccessDenied =
        error instanceof HttpError &&
        (error.status === 401 || error.status === 403 || error.status === 404);
      return isAccessDenied
        ? { url: '', restricted: true }
        : { url: '', restricted: false, failed: true };
    });
  const entry: MediaEntry = { result, references: 0, url: '', size: 0 };
  mediaCache.set(key, entry);
  return entry;
}

export function acquireMediaUrl(rawUrl: string, accessCode?: string | null): MediaLease {
  const trimmed = rawUrl.trim();
  const mediaId = extractMediaId(trimmed);
  if (!mediaId) {
    return {
      result: Promise.resolve({ url: trimmed, restricted: false }),
      release: () => undefined,
    };
  }

  const generation = syncSessionGeneration();
  const codeKey = accessCode ? `c${getAccessCodeRevision()}` : 'n';
  const key = `${generation}:${codeKey}:${mediaId}`;
  const entry = mediaCache.get(key) ?? fetchEntry(key, mediaId, generation, accessCode);
  idleKeys.delete(key);
  entry.references += 1;
  let released = false;
  return {
    result: entry.result,
    release() {
      if (released || mediaCache.get(key) !== entry) return;
      released = true;
      entry.references -= 1;
      if (entry.references || !entry.url) return;
      if (entry.size > MAX_IDLE_MEDIA_BYTES) {
        evict(key, entry);
      } else {
        idleKeys.add(key);
        trimCache();
      }
    },
  };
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
    const media = acquireMediaUrl(rawUrl, accessCode);
    void media.result.then((result) => {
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
      media.release();
    };
  }, [rawUrl, accessCode, needsFetch, generation, codeRevision]);

  if (
    resolved &&
    (resolved.raw !== rawUrl ||
      resolved.generation !== generation ||
      resolved.codeRevision !== codeRevision ||
      resolved.accessCode !== accessCode)
  ) {
    setResolved(null);
  }

  if (!needsFetch) return { url: rawUrl, restricted: false };
  if (!resolved) return { url: '', restricted: false };
  return { url: resolved.url, restricted: resolved.restricted, failed: resolved.failed };
}

export function useMediaUrl(rawUrl: string): string {
  return useMediaAccess(rawUrl).url;
}
