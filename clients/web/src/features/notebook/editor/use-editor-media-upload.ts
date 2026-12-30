import type { Editor } from '@tiptap/react';
import { useCallback, useEffect, useRef, useState } from 'react';
import type { MediaAssetResponse } from '@core/api';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { mediaApi, type MediaKind } from '@core/media/media-api';
import { useEditorActiveUpload, useEditorNotebookId } from '@core/media/use-media-url';

export interface UseEditorMediaUploadOptions {
  editor: Editor;
  kind: MediaKind;
}

export function useEditorMediaUpload({ editor, kind }: UseEditorMediaUploadOptions) {
  const t = useTranslator();
  const notebookId = useEditorNotebookId();
  const [uploading, setUploading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  useEditorActiveUpload(uploading);

  const clearError = useCallback(() => setError(null), []);

  const upload = useCallback(
    async (
      file: File | undefined,
      onUploaded: (asset: MediaAssetResponse) => void,
    ): Promise<void> => {
      if (!file || editor.isDestroyed || !editor.isEditable) {
        return;
      }

      setUploading(true);
      setError(null);
      try {
        const uploaded = await mediaApi.upload(file, kind, notebookId);
        if (!mountedRef.current || editor.isDestroyed || !editor.isEditable) {
          return;
        }
        onUploaded(uploaded);
      } catch (reason) {
        if (mountedRef.current) {
          setError(describeProblem(reason, t).message);
        }
      } finally {
        if (mountedRef.current) {
          setUploading(false);
        }
        if (inputRef.current) {
          inputRef.current.value = '';
        }
      }
    },
    [editor, kind, notebookId, t],
  );

  return {
    inputRef,
    uploading,
    error,
    clearError,
    upload,
  };
}
