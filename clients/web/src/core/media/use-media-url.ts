import { createContext, useContext, useEffect, useState } from 'react';
import { extractMediaId, resolveMediaAccess } from './media-api';

export const EditorNotebookContext = createContext<string | undefined>(undefined);

export function useEditorNotebookId(): string | undefined {
  return useContext(EditorNotebookContext);
}

export interface MediaAccessState {
  url: string;
  restricted: boolean;
}

export function useMediaAccess(rawUrl: string): MediaAccessState {
  const notebookId = useEditorNotebookId();
  const needsSigning = extractMediaId(rawUrl) !== null;
  const [resolved, setResolved] = useState<{
    raw: string;
    url: string;
    restricted: boolean;
  } | null>(null);

  useEffect(() => {
    if (!needsSigning) {
      return;
    }

    let cancelled = false;
    void resolveMediaAccess(rawUrl, notebookId).then(
      (result) => {
        if (!cancelled) {
          setResolved({ raw: rawUrl, url: result.url, restricted: result.restricted });
        }
      },
      () => {
        if (!cancelled) {
          setResolved({ raw: rawUrl, url: '', restricted: true });
        }
      },
    );

    return () => {
      cancelled = true;
    };
  }, [rawUrl, notebookId, needsSigning]);

  if (!needsSigning) {
    return { url: rawUrl, restricted: false };
  }

  if (resolved?.raw === rawUrl) {
    return { url: resolved.url, restricted: resolved.restricted };
  }

  return { url: '', restricted: false };
}

export function useMediaUrl(rawUrl: string): string {
  return useMediaAccess(rawUrl).url;
}
