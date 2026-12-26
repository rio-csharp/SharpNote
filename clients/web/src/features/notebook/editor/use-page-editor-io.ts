import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useCallback, useState } from 'react';
import { blockApi, type MarkdownImportMode } from '@core/blocks/block-api';
import { useTranslator } from '@core/i18n/translator';
import type { PageFileFormat } from './EditorHeaderActions';

interface UsePageEditorIoOptions {
  pageId: string;
  pageSlug: string;
  accessCode: string | null;
  blocksQueryKey: readonly unknown[];
  onCloseMenu: () => void;
  onPageUpdated: () => void;
}

export function usePageEditorIo({
  pageId,
  pageSlug,
  accessCode,
  blocksQueryKey,
  onCloseMenu,
  onPageUpdated,
}: UsePageEditorIoOptions) {
  const t = useTranslator();
  const queryClient = useQueryClient();
  const [importFormat, setImportFormat] = useState<PageFileFormat | null>(null);
  const [exporting, setExporting] = useState(false);
  const [exportError, setExportError] = useState<string | null>(null);

  const importMutation = useMutation({
    mutationFn: ({ format, text, mode }: { format: PageFileFormat; text: string; mode: MarkdownImportMode }) =>
      format === 'native'
        ? blockApi.importNative(pageId, { document: text, mode })
        : blockApi.importMarkdown(pageId, { markdown: text, mode }),
    onMutate: async () => {
      await queryClient.cancelQueries({ queryKey: blocksQueryKey });
    },
    onSuccess: async (importedBlocks) => {
      await queryClient.cancelQueries({ queryKey: blocksQueryKey });
      queryClient.setQueryData(blocksQueryKey, importedBlocks);
      setImportFormat(null);
      onPageUpdated();
    },
    onError: () => {
      void queryClient.invalidateQueries({ queryKey: blocksQueryKey, exact: true });
    },
  });

  const { reset: resetImport } = importMutation;

  const openImport = useCallback(
    (format: PageFileFormat) => {
      onCloseMenu();
      resetImport();
      setImportFormat(format);
    },
    [onCloseMenu, resetImport],
  );

  const closeImport = useCallback(() => {
    setImportFormat(null);
  }, []);

  const handleExport = useCallback(
    async (format: PageFileFormat): Promise<void> => {
      onCloseMenu();
      setExportError(null);
      setExporting(true);
      try {
        const native = format === 'native';
        const content = native
          ? await blockApi.exportNative(pageId, accessCode)
          : await blockApi.exportMarkdown(pageId, accessCode);
        const blob = new Blob([content], {
          type: native ? 'application/json' : 'text/markdown;charset=utf-8',
        });
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = `${pageSlug || 'page'}.${native ? 'sharpnote' : 'md'}`;
        document.body.appendChild(link);
        link.click();
        link.remove();
        URL.revokeObjectURL(url);
      } catch {
        setExportError(t('editor.exportFailed'));
      } finally {
        setExporting(false);
      }
    },
    [accessCode, onCloseMenu, pageId, pageSlug, t],
  );

  return {
    importFormat,
    importMutation,
    exporting,
    exportError,
    openImport,
    closeImport,
    handleExport,
  };
}
