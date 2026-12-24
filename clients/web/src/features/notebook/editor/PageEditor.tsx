import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { EditorContent, useEditor } from '@tiptap/react';
import 'katex/dist/katex.min.css';
import {
  useCallback,
  useEffect,
  useImperativeHandle,
  useMemo,
  useRef,
  useState,
  type MouseEvent as ReactMouseEvent,
  type ReactNode,
  type Ref,
} from 'react';
import { createPortal } from 'react-dom';
import { blockApi, type BlockResponse, type MarkdownImportMode } from '@core/blocks/block-api';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { useEditorFontSizeStore } from '@core/editor/editor-font-size-store';
import { HttpError } from '@core/http/http-error';
import { translate, useTranslator } from '@core/i18n/translator';
import { useAudioPlayerStore } from '@core/media/audio-player-store';
import { EditorNotebookContext } from '@core/media/use-media-url';
import type { PageDetail } from '@core/pages/page-api';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import {
  blocksToDoc,
  docToFlatBlocks,
  extractOutlineFromDoc,
  type OutlineItem,
} from './block-adapter';
import { diffBlocksToOps, hasBlockChanges } from './block-diff';
import { BlockDragHandle } from './BlockDragHandle';
import { createEditorExtensions } from './create-extensions';
import './editor-styles.css';
import { FootnotePopover, type FootnotePopoverTarget } from './FootnotePopover';
import { WordPronunciationPopover, type WordPopoverTarget } from './WordPronunciationPopover';
import {
  EditorHeaderActions,
  type EditorHeaderState,
  type PageFileFormat,
} from './EditorHeaderActions';
import { FormattingBubbleMenu } from './FormattingBubbleMenu';
import { expandAllFoldedHeadings } from './heading-fold-extension';
import { PageImportModal } from './PageImportModal';
import { draftBaseline, usePageDraft } from './use-page-draft';
import { SlashCommandMenu } from './SlashCommandMenu';

const MAX_OPS_PER_BATCH = 500;
const OUTLINE_DEBOUNCE_MS = 180;

export interface PageEditorHandle {
  discardDraft: () => void;
  revealBlock: (blockId: string) => void;
}

export interface PageEditorProps {
  ref?: Ref<PageEditorHandle>;
  page: PageDetail;
  accessCode: string | null;
  codeEpoch?: number;
  canWrite: boolean;
  emptyContentFallback?: ReactNode;
  headerActionsSlot?: HTMLElement | null;
  onHeaderStateChange?: (state: EditorHeaderState | null) => void;
  initialRevealBlockId?: string | null;
  onRevealHandled?: () => void;
  onPageUpdated: () => void;
  onOutlineChange: (items: OutlineItem[]) => void;
  onDirtyChange?: (dirty: boolean) => void;
}

function isConflictError(error: unknown): boolean {
  return error instanceof HttpError && error.status === 409;
}

export function PageEditor({
  ref,
  page,
  accessCode,
  codeEpoch = 0,
  canWrite,
  emptyContentFallback = null,
  headerActionsSlot = null,
  onHeaderStateChange,
  initialRevealBlockId = null,
  onRevealHandled,
  onPageUpdated,
  onOutlineChange,
  onDirtyChange,
}: PageEditorProps) {
  const t = useTranslator();
  const { user } = useAuth();
  const blocksQueryKey = useMemo(
    () => ['pages', page.notebookId, 'blocks', page.id, codeEpoch] as const,
    [page.notebookId, page.id, codeEpoch],
  );

  const blocksQuery = useQuery({
    queryKey: blocksQueryKey,
    queryFn: ({ signal }) => blockApi.list(page.id, accessCode, signal),
    refetchOnMount: user && canWrite ? 'always' : true,
    retry: false,
  });

  if (blocksQuery.isPending) {
    return (
      <div className="flex flex-1 items-center justify-center py-12">
        <p className="text-sm text-muted" role="status">
          {t('notebooks.loading')}
        </p>
      </div>
    );
  }

  if (blocksQuery.isError && !blocksQuery.data) {
    return (
      <div className="flex flex-col items-center gap-3 py-12 text-center">
        <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
          {describeProblem(blocksQuery.error, t).message}
        </p>
        <button className="btn btn--tonal" type="button" onClick={() => void blocksQuery.refetch()}>
          {t('notebooks.retry')}
        </button>
      </div>
    );
  }

  return (
    <PageEditorCanvas
      key={JSON.stringify([user?.id, page.id, canWrite])}
      userId={user?.id}
      blocksVerified={blocksQuery.isSuccess && blocksQuery.fetchStatus === 'idle'}
      ref={ref}
      page={page}
      blocks={blocksQuery.data ?? []}
      blocksQueryKey={blocksQueryKey}
      accessCode={accessCode}
      canWrite={canWrite}
      emptyContentFallback={emptyContentFallback}
      headerActionsSlot={headerActionsSlot}
      onHeaderStateChange={onHeaderStateChange}
      initialRevealBlockId={initialRevealBlockId}
      onRevealHandled={onRevealHandled}
      onPageUpdated={onPageUpdated}
      onOutlineChange={onOutlineChange}
      onDirtyChange={onDirtyChange}
      onRefetchBlocks={async () => {
        const result = await blocksQuery.refetch();
        if (result.status !== 'success') {
          return { ok: false, data: null, error: result.error };
        }
        return { ok: true, data: result.data, error: null };
      }}
    />
  );
}

interface RefetchBlocksResult {
  ok: boolean;
  data: BlockResponse[] | null;
  error: unknown;
}

interface PageEditorCanvasProps {
  userId: string | undefined;
  blocksVerified: boolean;
  ref?: Ref<PageEditorHandle>;
  page: PageDetail;
  blocks: BlockResponse[];
  blocksQueryKey: readonly unknown[];
  accessCode: string | null;
  canWrite: boolean;
  emptyContentFallback: ReactNode;
  headerActionsSlot: HTMLElement | null;
  onHeaderStateChange?: (state: EditorHeaderState | null) => void;
  initialRevealBlockId: string | null;
  onRevealHandled?: () => void;
  onPageUpdated: () => void;
  onOutlineChange: (items: OutlineItem[]) => void;
  onDirtyChange?: (dirty: boolean) => void;
  onRefetchBlocks: () => Promise<RefetchBlocksResult>;
}

function PageEditorCanvas({
  userId,
  blocksVerified,
  ref,
  page,
  blocks,
  blocksQueryKey,
  accessCode,
  canWrite,
  emptyContentFallback,
  headerActionsSlot,
  onHeaderStateChange,
  initialRevealBlockId,
  onRevealHandled,
  onPageUpdated,
  onOutlineChange,
  onDirtyChange,
  onRefetchBlocks,
}: PageEditorCanvasProps) {
  const t = useTranslator();
  const fontSize = useEditorFontSizeStore((s) => s.fontSize);
  const drafts = usePageDraft(userId, page.id);
  const { draft } = drafts;
  const [invalidDraft, setInvalidDraft] = useState(false);
  const queryClient = useQueryClient();
  const editorContainerRef = useRef<HTMLDivElement | null>(null);
  const baselineRef = useRef<BlockResponse[]>(blocks);
  const lastSyncedBlocksRef = useRef<BlockResponse[] | null>(blocks);
  const focusFrameRef = useRef<number | null>(null);
  const outlineTimerRef = useRef<number | null>(null);
  const isDirtyRef = useRef(false);
  const isEditingRef = useRef(false);

  const onOutlineChangeRef = useRef(onOutlineChange);
  const onDirtyChangeRef = useRef(onDirtyChange);

  useEffect(() => {
    onOutlineChangeRef.current = onOutlineChange;
    onDirtyChangeRef.current = onDirtyChange;
  }, [onOutlineChange, onDirtyChange]);

  useEffect(() => {
    return () => {
      onDirtyChangeRef.current?.(false);
      if (focusFrameRef.current !== null) {
        window.cancelAnimationFrame(focusFrameRef.current);
      }
      if (outlineTimerRef.current !== null) {
        window.clearTimeout(outlineTimerRef.current);
      }
    };
  }, []);

  const [isEditing, setIsEditing] = useState(false);
  const [saveError, setSaveError] = useState<unknown>(null);
  const [saveValidationMessage, setSaveValidationMessage] = useState<string | null>(null);
  const [exportError, setExportError] = useState<string | null>(null);
  const [confirmDiscardOpen, setConfirmDiscardOpen] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);
  const [importFormat, setImportFormat] = useState<PageFileFormat | null>(null);
  const [exporting, setExporting] = useState(false);
  const [wordPopover, setWordPopover] = useState<WordPopoverTarget | null>(null);
  const [footnotePopover, setFootnotePopover] = useState<FootnotePopoverTarget | null>(null);

  const effectiveEditing = isEditing;

  useEffect(() => {
    isEditingRef.current = effectiveEditing;
    if (effectiveEditing) {
      useAudioPlayerStore.getState().stopAll();
    }
  }, [effectiveEditing]);

  useEffect(() => {
    return () => {
      useAudioPlayerStore.getState().stopAll();
    };
  }, [page.id]);

  const [syncFailed, setSyncFailed] = useState(false);
  const canEdit = canWrite && draft === null && !syncFailed;
  const draftConflict = draft && draft.baseline !== draftBaseline(blocks);

  const extensions = useMemo(
    () =>
      createEditorExtensions({
        getPlaceholder: () => translate('editor.placeholder'),
        getExpandLabel: () => translate('editor.expandSection'),
        getCollapseLabel: () => translate('editor.collapseSection'),
      }),
    [],
  );

  const initialDoc = useMemo(() => blocksToDoc(blocks), [blocks]);

  const editor = useEditor(
    {
      extensions,
      content: initialDoc,
      editable: false,
      onUpdate: ({ editor: instance, transaction }) => {
        if (instance.isDestroyed || !transaction.docChanged) return;
        if (isEditingRef.current) drafts.schedule(instance, baselineRef.current);
        if (isEditingRef.current && !isDirtyRef.current) {
          isDirtyRef.current = true;
          onDirtyChangeRef.current?.(true);
        }
        if (outlineTimerRef.current !== null) {
          window.clearTimeout(outlineTimerRef.current);
        }
        outlineTimerRef.current = window.setTimeout(() => {
          outlineTimerRef.current = null;
          if (!instance.isDestroyed) {
            onOutlineChangeRef.current(extractOutlineFromDoc(instance.getJSON()));
          }
        }, OUTLINE_DEBOUNCE_MS);
      },
    },
    [extensions],
  );

  const revealBlock = useCallback(
    (blockId: string): boolean => {
      if (!editor || editor.isDestroyed || !editor.isInitialized) {
        return false;
      }

      expandAllFoldedHeadings(editor);

      let targetPos: number | null = null;
      editor.state.doc.descendants((node, pos) => {
        if (targetPos !== null) {
          return false;
        }
        if ((node.attrs as { blockId?: unknown } | null)?.blockId === blockId) {
          targetPos = pos;
          return false;
        }
        return true;
      });

      const domNode = targetPos !== null ? editor.view.nodeDOM(targetPos) : null;
      const target =
        domNode instanceof Element
          ? domNode
          : (editorContainerRef.current?.querySelector(
              `[data-block-id="${CSS.escape(blockId)}"]`,
            ) ?? null);

      if (!target) {
        return false;
      }

      window.requestAnimationFrame(() => {
        target.scrollIntoView({ behavior: 'smooth', block: 'center' });
      });
      return true;
    },
    [editor],
  );

  useImperativeHandle(
    ref,
    () => ({
      discardDraft: drafts.remove,
      revealBlock(blockId: string) {
        revealBlock(blockId);
      },
    }),
    [drafts.remove, revealBlock],
  );

  useEffect(() => {
    if (!initialRevealBlockId || !editor || editor.isDestroyed) {
      return;
    }
    if (revealBlock(initialRevealBlockId)) {
      onRevealHandled?.();
    }
  }, [initialRevealBlockId, editor, blocks, revealBlock, onRevealHandled]);

  useEffect(() => {
    if (!effectiveEditing) {
      isDirtyRef.current = false;
      onOutlineChangeRef.current(extractOutlineFromDoc(initialDoc));
      onDirtyChangeRef.current?.(false);
      if (editor && !editor.isDestroyed && editor.options.editable) {
        editor.setEditable(false, true);
      }
    }
  }, [initialDoc, effectiveEditing, editor]);

  useEffect(() => {
    if (!editor || editor.isDestroyed || effectiveEditing) {
      return;
    }
    if (lastSyncedBlocksRef.current === blocks) {
      return;
    }
    lastSyncedBlocksRef.current = blocks;
    baselineRef.current = blocks;
    const doc = blocksToDoc(blocks);
    editor.commands.setContent(doc, { emitUpdate: false });
    editor.setEditable(false, true);
    onOutlineChangeRef.current(extractOutlineFromDoc(doc));
  }, [editor, blocks, effectiveEditing]);

  useDismissibleMenu(menuOpen, () => setMenuOpen(false), '[data-page-editor-menu]');

  const hasUnsavedChanges = useCallback((): boolean => {
    if (!isEditing || !editor || editor.isDestroyed) return false;
    const flat = docToFlatBlocks(editor.getJSON());
    return hasBlockChanges(baselineRef.current, flat);
  }, [isEditing, editor]);

  useEffect(() => {
    if (!isEditing) return;
    const onBeforeUnload = (event: BeforeUnloadEvent) => {
      if (hasUnsavedChanges()) {
        event.preventDefault();
      }
    };
    window.addEventListener('beforeunload', onBeforeUnload);
    return () => window.removeEventListener('beforeunload', onBeforeUnload);
  }, [isEditing, hasUnsavedChanges]);

  const saveMutation = useMutation({
    mutationFn: async () => {
      if (!editor || editor.isDestroyed) return;
      const flat = docToFlatBlocks(editor.getJSON());
      const ops = diffBlocksToOps(baselineRef.current, flat);

      if (ops.length > MAX_OPS_PER_BATCH) {
        throw new Error('TOO_MANY_OPS');
      }

      if (ops.length > 0) {
        await blockApi.applyBatch(page.id, { ops });
      }
    },
    onMutate: () => {
      drafts.flush();
      setSaveError(null);
      setSaveValidationMessage(null);
      if (editor && !editor.isDestroyed) {
        editor.setEditable(false, true);
      }
    },
    onSuccess: async () => {
      const refreshed = await onRefetchBlocks();
      setSyncFailed(!refreshed.ok);
      drafts.remove();
      isDirtyRef.current = false;
      onDirtyChangeRef.current?.(false);
      setIsEditing(false);
      if (editor && !editor.isDestroyed) {
        editor.setEditable(false, true);
      }
      onPageUpdated();
    },
    onError: (error) => {
      if (editor && !editor.isDestroyed) {
        editor.setEditable(true, true);
      }
      if (error instanceof Error && error.message === 'TOO_MANY_OPS') {
        setSaveValidationMessage(t('editor.tooManyOps'));
      } else {
        setSaveError(error);
      }
    },
  });

  const importMutation = useMutation({
    mutationFn: ({ text, mode }: { text: string; mode: MarkdownImportMode }) =>
      importFormat === 'native'
        ? blockApi.importNative(page.id, { document: text, mode })
        : blockApi.importMarkdown(page.id, { markdown: text, mode }),
    onSuccess: (importedBlocks) => {
      queryClient.setQueryData(blocksQueryKey, importedBlocks);
      setImportFormat(null);
      onPageUpdated();
    },
  });

  const saveFlushersRef = useRef<Set<() => void>>(new Set());
  const registerSaveFlush = useCallback((flush: () => void) => {
    saveFlushersRef.current.add(flush);
    return () => {
      saveFlushersRef.current.delete(flush);
    };
  }, []);

  const editorNotebookContextValue = useMemo(
    () => ({ notebookId: page.notebookId, accessCode, registerSaveFlush }),
    [page.notebookId, accessCode, registerSaveFlush],
  );

  const triggerSave = useCallback(() => {
    if (saveMutation.isPending) return;
    const active = document.activeElement;
    if (
      active instanceof HTMLElement &&
      (active instanceof HTMLInputElement || active instanceof HTMLTextAreaElement) &&
      active.closest('.sn-editor')
    ) {
      active.blur();
    }
    for (const flush of saveFlushersRef.current) {
      flush();
    }
    saveMutation.mutate();
  }, [saveMutation]);

  useEffect(() => {
    if (!isEditing) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.metaKey || event.ctrlKey) && (event.key === 's' || event.key === 'Enter')) {
        if (event.target instanceof Element && event.target.closest('dialog')) {
          return;
        }
        event.preventDefault();
        triggerSave();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isEditing, triggerSave]);

  function startEditing(restore = false): void {
    if (!editor || editor.isDestroyed) return;
    if (restore) {
      if (!draft || !blocksVerified || draftConflict || !canWrite) return;
      try {
        const doc = editor.schema.nodeFromJSON(JSON.parse(draft.content));
        doc.check();
        if (doc.type !== editor.schema.topNodeType) throw new Error('Invalid document');
        editor.commands.setContent(doc, { emitUpdate: false, errorOnInvalidContent: true });
        onOutlineChangeRef.current(extractOutlineFromDoc(editor.getJSON()));
      } catch {
        setInvalidDraft(true);
        return;
      }
    } else if (!canEdit) return;
    baselineRef.current = blocks;
    isDirtyRef.current = restore;
    onDirtyChangeRef.current?.(restore);
    setSaveError(null);
    setSaveValidationMessage(null);
    setMenuOpen(false);
    setIsEditing(true);
    editor.setEditable(true, true);
    focusFrameRef.current = window.requestAnimationFrame(() => {
      focusFrameRef.current = null;
      if (
        !editor.isDestroyed &&
        editor.isInitialized &&
        !(document.activeElement instanceof HTMLInputElement) &&
        !(document.activeElement instanceof HTMLTextAreaElement)
      ) {
        editor.commands.focus('end', { scrollIntoView: false });
      }
    });
  }

  function finishDiscard(): void {
    drafts.remove();
    setConfirmDiscardOpen(false);
    isDirtyRef.current = false;
    onDirtyChangeRef.current?.(false);
    setIsEditing(false);
    setSaveError(null);
    setSaveValidationMessage(null);
    if (editor && !editor.isDestroyed) {
      const doc = blocksToDoc(blocks);
      editor.commands.setContent(doc, { emitUpdate: false });
      editor.setEditable(false, true);
      onOutlineChangeRef.current(extractOutlineFromDoc(doc));
    }
  }

  function handleCancelClick(): void {
    if (hasUnsavedChanges()) {
      setConfirmDiscardOpen(true);
    } else {
      finishDiscard();
    }
  }

  async function handleReloadLatest(): Promise<void> {
    setSaveError(null);
    setSaveValidationMessage(null);
    const result = await onRefetchBlocks();
    if (!result.ok || !result.data) {
      setSaveError(result.error ?? new Error('Reload failed'));
      return;
    }
    drafts.remove();
    if (editor && !editor.isDestroyed) {
      baselineRef.current = result.data;
      lastSyncedBlocksRef.current = result.data;
      const doc = blocksToDoc(result.data);
      editor.commands.setContent(doc, { emitUpdate: false });
      editor.setEditable(false, true);
      onOutlineChangeRef.current(extractOutlineFromDoc(doc));
    }
    isDirtyRef.current = false;
    onDirtyChangeRef.current?.(false);
    setIsEditing(false);
  }

  async function handleExport(format: PageFileFormat): Promise<void> {
    setMenuOpen(false);
    setExportError(null);
    setExporting(true);
    try {
      const native = format === 'native';
      const content = native
        ? await blockApi.exportNative(page.id, accessCode)
        : await blockApi.exportMarkdown(page.id, accessCode);
      const blob = new Blob([content], {
        type: native ? 'application/json' : 'text/markdown;charset=utf-8',
      });
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `${page.slug || 'page'}.${native ? 'sharpnote' : 'md'}`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
    } catch {
      setExportError(t('editor.exportFailed'));
    } finally {
      setExporting(false);
    }
  }

  function handleReadClick(event: ReactMouseEvent<HTMLDivElement>): void {
    if (isEditing) return;
    if (!(event.target instanceof Element)) return;

    const audioMark = event.target.closest('span[data-audio-href]');
    if (audioMark) {
      const href = audioMark.getAttribute('data-audio-href')?.trim();
      if (href) {
        useAudioPlayerStore.getState().toggleInline(`audio-mark:${href}`, href, accessCode);
        return;
      }
    }

    const pronunciation = event.target.closest('span[data-pronunciation]');
    if (pronunciation) {
      const word = pronunciation.textContent?.trim();
      if (word) {
        const lower = word.toLowerCase();
        useAudioPlayerStore
          .getState()
          .toggleInline(`pronunciation:${lower}`, `/api/pronunciations/${encodeURIComponent(lower)}/audio`);

        const container = editorContainerRef.current;
        if (container) {
          const containerRect = container.getBoundingClientRect();
          const spanRect = pronunciation.getBoundingClientRect();
          const popoverWidth = Math.min(320, Math.max(240, containerRect.width - 16));
          const left = Math.max(
            0,
            Math.min(spanRect.left - containerRect.left, Math.max(0, containerRect.width - popoverWidth)),
          );
          setWordPopover({
            word,
            top: spanRect.bottom - containerRect.top + 6,
            left,
          });
        }
        return;
      }
    }

    const fnRef = event.target.closest('sup[data-footnote-ref]');
    if (!fnRef) return;
    const id = fnRef.getAttribute('data-footnote-ref');
    if (!id) return;
    const container = editorContainerRef.current;
    const target = container?.querySelector(`[data-footnote-id="${CSS.escape(id)}"]`);
    if (container && target) {
      const text = (target.querySelector('.sn-footnote__body')?.textContent ?? target.textContent ?? '').trim();
      const containerRect = container.getBoundingClientRect();
      const refRect = fnRef.getBoundingClientRect();
      const popoverWidth = Math.min(320, Math.max(240, containerRect.width - 16));
      const left = Math.max(
        0,
        Math.min(refRect.left - containerRect.left, Math.max(0, containerRect.width - popoverWidth)),
      );
      setWordPopover(null);
      setFootnotePopover({
        id,
        text: text || t('editor.footnoteEmpty'),
        top: refRect.bottom - containerRect.top + 6,
        left,
      });
    } else if (target) {
      target.scrollIntoView({ behavior: 'smooth', block: 'center' });
    }
  }

  const audioErrorKey = useAudioPlayerStore((s) => s.errorKey);
  const clearAudioError = useAudioPlayerStore((s) => s.clearError);

  const showEmptyReadState = !effectiveEditing && !syncFailed && blocks.length === 0;
  const conflictFailure = isConflictError(saveError);

  const openImport = (format: PageFileFormat) => {
    setMenuOpen(false);
    importMutation.reset();
    setImportFormat(format);
  };

  const headerActionsRef = useRef({
    onStartEditing: () => startEditing(),
    onCancel: handleCancelClick,
    onSave: triggerSave,
    onOpenImport: openImport,
    onExport: (format: PageFileFormat) => void handleExport(format),
  });
  useEffect(() => {
    headerActionsRef.current = {
      onStartEditing: () => startEditing(),
      onCancel: handleCancelClick,
      onSave: triggerSave,
      onOpenImport: openImport,
      onExport: (format: PageFileFormat) => void handleExport(format),
    };
  });

  useEffect(() => {
    if (!onHeaderStateChange) return;
    onHeaderStateChange({
      isEditing: effectiveEditing,
      canEdit,
      saving: saveMutation.isPending,
      exporting,
      onStartEditing: () => headerActionsRef.current.onStartEditing(),
      onCancel: () => headerActionsRef.current.onCancel(),
      onSave: () => headerActionsRef.current.onSave(),
      onOpenImport: (format) => headerActionsRef.current.onOpenImport(format),
      onExport: (format) => headerActionsRef.current.onExport(format),
    });
  }, [onHeaderStateChange, effectiveEditing, canEdit, saveMutation.isPending, exporting]);

  useEffect(() => {
    if (!onHeaderStateChange) return;
    return () => onHeaderStateChange(null);
  }, [onHeaderStateChange]);

  const actionControls = (
    <EditorHeaderActions
      isEditing={effectiveEditing}
      canEdit={canEdit}
      saving={saveMutation.isPending}
      exporting={exporting}
      menuOpen={menuOpen}
      onStartEditing={() => startEditing()}
      onCancel={handleCancelClick}
      onSave={triggerSave}
      onToggleMenu={() => setMenuOpen((o) => !o)}
      onOpenImport={openImport}
      onExport={(format) => void handleExport(format)}
    />
  );

  return (
    <div className={`flex flex-col gap-5 ${effectiveEditing ? 'pb-[45vh]' : 'pb-8'}`}>
      {onHeaderStateChange ? null : headerActionsSlot ? (
        createPortal(actionControls, headerActionsSlot)
      ) : (
        <div className="flex items-center justify-end gap-2">
          {actionControls}
        </div>
      )}

      {syncFailed && (
        <div role="alert" className="flex items-center justify-between gap-2 text-sm">
          {t('editor.syncFailed')}
          <button
            type="button"
            className="btn btn--tonal"
            onClick={() => void onRefetchBlocks().then((result) => setSyncFailed(!result.ok))}
          >
            {t('editor.reloadLatest')}
          </button>
        </div>
      )}
      {drafts.failed && <p role="alert">{t('editor.draft.storageError')}</p>}
      {draft && !effectiveEditing && canWrite && (
        <div
          className="flex flex-wrap items-center gap-3 rounded-xl bg-card px-4 py-3 text-sm"
          role="status"
        >
          <>
              <span>
                {t(
                  invalidDraft
                    ? 'editor.draft.invalid'
                    : draftConflict
                      ? 'editor.draft.conflict'
                      : 'editor.draft.available',
                )}
              </span>
              {!draftConflict && !invalidDraft && (
                <button
                  className="btn btn--tonal"
                  type="button"
                  disabled={!blocksVerified}
                  onClick={() => startEditing(true)}
                >
                  {t('editor.draft.restore')}
                </button>
              )}
              <a
                className="btn btn--tonal"
                download={`${page.slug}.draft.json`}
                href={`data:application/json;charset=utf-8,${encodeURIComponent(draft.content)}`}
              >
                {t('editor.draft.download')}
              </a>
              <button type="button" onClick={() => setConfirmDiscardOpen(true)}>
                {t('editor.draft.discard')}
              </button>
          </>
        </div>
      )}

      {(saveError !== null || saveValidationMessage !== null) && (
        <div
          className="flex flex-wrap items-center justify-between gap-2 rounded-xl bg-error-soft px-3.5 py-2.5 text-sm text-on-error-soft"
          role="alert"
        >
          <span>{saveValidationMessage ?? describeProblem(saveError, t).message}</span>
          {conflictFailure && (
            <button
              type="button"
              className="btn btn--tonal h-7 px-2.5 text-xs"
              onClick={() => void handleReloadLatest()}
            >
              {t('editor.reloadLatest')}
            </button>
          )}
        </div>
      )}

      {exportError && (
        <p className="rounded-xl bg-error-soft px-3.5 py-2 text-sm text-on-error-soft" role="alert">
          {exportError}
        </p>
      )}

      {audioErrorKey && (
        <div
          className="flex items-center justify-between gap-2 rounded-xl bg-error-soft px-3.5 py-2 text-sm text-on-error-soft"
          role="alert"
        >
          <span>{t(audioErrorKey)}</span>
          <button
            type="button"
            className="btn btn--text h-6 px-2 text-xs"
            onClick={clearAudioError}
          >
            {t('notebooks.close')}
          </button>
        </div>
      )}

      {showEmptyReadState &&
        (emptyContentFallback ?? (
          <div className="flex flex-col items-center gap-2 rounded-2xl border border-dashed border-line-strong/40 bg-card/45 px-6 py-14 text-center">
            <p className="text-sm font-medium text-ink">{t('editor.emptyDocument')}</p>
            {canEdit && <p className="text-xs text-muted">{t('editor.emptyDocumentHint')}</p>}
          </div>
        ))}

      <EditorNotebookContext.Provider value={editorNotebookContextValue}>
        <div
          ref={editorContainerRef}
          onClick={handleReadClick}
          data-font-size={fontSize}
          className={`sn-editor relative ${effectiveEditing ? 'pl-11' : 'sn-editor--readonly'} ${showEmptyReadState ? 'hidden' : ''}`}
        >
          {editor && effectiveEditing && !saveMutation.isPending && (
            <>
              <FormattingBubbleMenu editor={editor} containerRef={editorContainerRef} />
              <SlashCommandMenu editor={editor} containerRef={editorContainerRef} />
              <BlockDragHandle editor={editor} containerRef={editorContainerRef} />
            </>
          )}
          {!effectiveEditing && wordPopover && (
            <WordPronunciationPopover
              target={wordPopover}
              onClose={() => setWordPopover(null)}
            />
          )}
          {!effectiveEditing && footnotePopover && (
            <FootnotePopover
              target={footnotePopover}
              onClose={() => setFootnotePopover(null)}
            />
          )}
          <EditorContent editor={editor} />
        </div>
      </EditorNotebookContext.Provider>

      {confirmDiscardOpen && (
        <ConfirmModal
          title={t('editor.unsavedTitle')}
          body={t('editor.unsavedBody')}
          cancelLabel={t('editor.keepEditing')}
          confirmLabel={t('editor.discard')}
          onCancel={() => setConfirmDiscardOpen(false)}
          onConfirm={finishDiscard}
        />
      )}

      {importFormat && canEdit && (
        <PageImportModal
          format={importFormat}
          pending={importMutation.isPending}
          error={importMutation.error}
          onClose={() => setImportFormat(null)}
          onSubmit={(text, mode) => importMutation.mutate({ text, mode })}
        />
      )}
    </div>
  );
}
