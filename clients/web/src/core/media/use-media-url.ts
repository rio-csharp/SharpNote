import { createContext, useContext, useEffect, useRef, useState } from 'react';
import { extractMediaId, resolveMediaAccess } from './media-api';

export interface EditorNotebookContextValue {
  notebookId?: string;
  accessCode?: string | null;
  registerSaveFlush?: (flush: () => void) => () => void;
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

export interface MediaAccessState {
  url: string;
  restricted: boolean;
}

export function useMediaAccess(rawUrl: string): MediaAccessState {
  const accessCode = useEditorAccessCode();
  const needsSigning = extractMediaId(rawUrl) !== null;
  const [resolved, setResolved] = useState<{
    raw: string;
    accessCode: string | null;
    url: string;
    restricted: boolean;
  } | null>(null);

  useEffect(() => {
    if (!needsSigning) {
      return;
    }

    let cancelled = false;
    void resolveMediaAccess(rawUrl, accessCode).then(
      (result) => {
        if (!cancelled) {
          setResolved({
            raw: rawUrl,
            accessCode,
            url: result.url,
            restricted: result.restricted,
          });
        }
      },
      () => {
        if (!cancelled) {
          setResolved({ raw: rawUrl, accessCode, url: '', restricted: true });
        }
      },
    );

    return () => {
      cancelled = true;
    };
  }, [rawUrl, accessCode, needsSigning]);

  if (!needsSigning) {
    return { url: rawUrl, restricted: false };
  }

  if (resolved?.raw === rawUrl && resolved.accessCode === accessCode) {
    return { url: resolved.url, restricted: resolved.restricted };
  }

  return { url: '', restricted: false };
}

export function useMediaUrl(rawUrl: string): string {
  return useMediaAccess(rawUrl).url;
}
