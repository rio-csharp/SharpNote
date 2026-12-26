import { useMutation, useQuery } from '@tanstack/react-query';
import { EditorContent, useEditor } from '@tiptap/react';
import 'katex/dist/katex.min.css';
import {
  useCallback,
  useEffect,
  useImperativeHandle,
  useMemo,
  useRef,
  useState,
  type ReactNode,
  type Ref,
} from 'react';
import { createPortal } from 'react-dom';
import { blockApi, type BlockResponse } from '@core/blocks/block-api';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { useEditorFontSizeStore } from '@core/editor/editor-font-size-store';
import { HttpError } from '@core/http/http-error';
import { translate, useTranslator } from '@core/i18n/translator';
import { useAudioPlayerStore } from '@core/media/audio-player-store';
import { EditorNotebookContext } from '@core/media/use-media-url';
import type { PageDetail } from '@core/pages/page-api';
import { deleteCachedPage, putCachedPage } from '@core/pages/page-cache';
import {
  clearAccessRevoked,
  isAccessRejectionError,
  isAccessRevoked,
  markAccessRevoked,
  pageKeys,
} from '@core/query/notebook-cache';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import {
  blocksToDoc,
  docToFlatBlocks,
  extractOutlineFromDoc,
  isGuid,
  type OutlineItem,
} from './block-adapter';
import { diffBlocksToOps, hasBlockChanges, MaxBlockDepthError } from './block-diff';
import { BlockDragHandle } from './BlockDragHandle';
import { createEditorExtensions } from './create-extensions';
import './editor-styles.css';
import { FootnotePopover } from './FootnotePopover';
import { WordPronunciationPopover } from './WordPronunciationPopover';
import {
  EditorHeaderActions,
  type EditorHeaderState,
  type PageFileFormat,
} from './EditorHeaderActions';
import { FormattingBubbleMenu } from './FormattingBubbleMenu';
import { expandAllFoldedHeadings } from './heading-fold-extension';
import { PageEditorBanners } from './PageEditorBanners';
import { PageImportModal } from './PageImportModal';
import { draftBaseline, usePageDraft } from './use-page-draft';
import { usePageEditorIo } from './use-page-editor-io';
import { useReadModeInteractions } from './use-read-mode-interactions';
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
    () => pageKeys.blocks(page.notebookId, page.id, codeEpoch),
    [page.notebookId, page.id, codeEpoch],
  );

  const blocksQuery = useQuery({
    queryKey: blocksQueryKey,
    queryFn: ({ signal }) => blockApi.list(page.id, accessCode, signal),
    refetchOnMount: user && canWrite ? 'always' : true,
    retry: false,
  });

  const currentContextKey = `blocks:${page.id}:${codeEpoch}:${user?.id ?? 'anon'}`;
  const blocksAccessRejected = blocksQuery.isError && isAccessRejectionError(blocksQuery.error);
  if (blocksAccessRejected) {
    markAccessRevoked(currentContextKey);
  } else if (blocksQuery.isSuccess && blocksQuery.fetchStatus === 'idle') {
    clearAccessRevoked(currentContextKey);
  }
  const accessRevoked = blocksAccessRejected || isAccessRevoked(currentContextKey);

  useEffect(() => {
    if (blocksAccessRejected) {
      void deleteCachedPage(user?.id, page.notebookId, page.id);
      return;
    }
    if (
      !accessCode &&
      blocksQuery.isSuccess &&
      blocksQuery.fetchStatus === 'idle' &&
      blocksQuery.data
    ) {
      void putCachedPage(user?.id, page.notebookId, page, blocksQuery.data);
    }
  }, [
    blocksAccessRejected,
    accessCode,
    blocksQuery.isSuccess,
    blocksQuery.fetchStatus,
    blocksQuery.data,
    user?.id,
    page,
  ]);

  if (blocksQuery.isPending) {
    return (
      <div className="flex flex-1 items-center justify-center py-12">
        <p className="text-sm text-muted" role="status">
          {t('notebooks.loading')}
        </p>
      </div>
    );
  }

  if (accessRevoked || (blocksQuery.isError && !blocksQuery.data)) {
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
  const [reloadError, setReloadError] = useState<unknown>(null);
  const [saveValidationMessage, setSaveValidationMessage] = useState<string | null>(null);
  const [confirmDiscardOpen, setConfirmDiscardOpen] = useState(false);
  const [confirmConflictReloadOpen, setConfirmConflictReloadOpen] = useState(false);
  const [isReloading, setIsReloading] = useState(false);
  const isReloadingRef = useRef(false);
  const [menuOpen, setMenuOpen] = useState(false);
  const [syncFailed, setSyncFailed] = useState(false);

  const closeMenu = useCallback(() => setMenuOpen(false), []);
  const io = usePageEditorIo({
    pageId: page.id,
    pageSlug: page.slug,
    accessCode,
    blocksQueryKey,
    onCloseMenu: closeMenu,
    onPageUpdated,
  });

  const { wordPopover, setWordPopover, footnotePopover, setFootnotePopover, handleReadClick } =
    useReadModeInteractions({
      isEditing,
      accessCode,
      containerRef: editorContainerRef,
    });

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

  const canEdit = canWrite && blocksVerified && draft === null && !syncFailed;
  const draftConflict = Boolean(draft && draft.baseline !== draftBaseline(blocks));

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

  useDismissibleMenu(menuOpen, closeMenu, '[data-page-editor-menu]');

  const localDirtyCountRef = useRef(0);
  const [activeUploadsCount, setActiveUploadsCount] = useState(0);
  const activeUploadsCountRef = useRef(0);

  const hasUnsavedChanges = useCallback((): boolean => {
    if (!isEditing || !editor || editor.isDestroyed) return false;
    if (localDirtyCountRef.current > 0) return true;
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
      const seenIds = new Set<string>();
      const tr = editor.state.tr;
      editor.state.doc.descendants((node, pos) => {
        if (!Object.prototype.hasOwnProperty.call(node.attrs, 'blockId')) {
          return true;
        }
        const rawBlockId: unknown = node.attrs['blockId'];
        const rawId = typeof rawBlockId === 'string' ? rawBlockId.trim() : '';
        if (isGuid(rawId) && !seenIds.has(rawId)) {
          seenIds.add(rawId);
          return true;
        }
        const newId = crypto.randomUUID();
        seenIds.add(newId);
        tr.setNodeMarkup(pos, undefined, { ...node.attrs, blockId: newId });
        return true;
      });
      if (tr.docChanged) {
        tr.setMeta('addToHistory', false);
        editor.view.dispatch(tr);
      }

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
      setReloadError(null);
      setSaveValidationMessage(null);
      if (editor && !editor.isDestroyed) {
        editor.setEditable(false, true);
      }
    },
    onSuccess: async () => {
      localDirtyCountRef.current = 0;
      const refreshed = await onRefetchBlocks();
      setSyncFailed(!refreshed.ok);
      drafts.remove();
      localDirtyCountRef.current = 0;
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
      } else if (error instanceof MaxBlockDepthError) {
        setSaveValidationMessage(t('problem.blockMaxDepthExceeded'));
      } else {
        setSaveError(error);
      }
    },
  });

  const saveFlushersRef = useRef<Set<() => void>>(new Set());
  const registerSaveFlush = useCallback((flush: () => void) => {
    saveFlushersRef.current.add(flush);
    return () => {
      saveFlushersRef.current.delete(flush);
    };
  }, []);

  const registerActiveUpload = useCallback(() => {
    activeUploadsCountRef.current += 1;
    setActiveUploadsCount(activeUploadsCountRef.current);
    return () => {
      activeUploadsCountRef.current = Math.max(0, activeUploadsCountRef.current - 1);
      setActiveUploadsCount(activeUploadsCountRef.current);
    };
  }, []);

  const registerLocalDirty = useCallback(() => {
    localDirtyCountRef.current += 1;
    if (isEditingRef.current && !isDirtyRef.current) {
      isDirtyRef.current = true;
      onDirtyChangeRef.current?.(true);
    }
    return () => {
      localDirtyCountRef.current = Math.max(0, localDirtyCountRef.current - 1);
      if (localDirtyCountRef.current === 0 && isEditingRef.current && editor && !editor.isDestroyed) {
        const flat = docToFlatBlocks(editor.getJSON());
        const stillDirty = hasBlockChanges(baselineRef.current, flat);
        isDirtyRef.current = stillDirty;
        onDirtyChangeRef.current?.(stillDirty);
      }
    };
  }, [editor]);

  const editorNotebookContextValue = useMemo(
    () => ({
      notebookId: page.notebookId,
      accessCode,
      registerSaveFlush,
      registerActiveUpload,
      registerLocalDirty,
    }),
    [page.notebookId, accessCode, registerSaveFlush, registerActiveUpload, registerLocalDirty],
  );

  const flushPendingEdits = useCallback(() => {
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
  }, []);

  const triggerSave = useCallback(() => {
    if (saveMutation.isPending || isReloadingRef.current || activeUploadsCountRef.current > 0) {
      return;
    }
    flushPendingEdits();
    saveMutation.mutate();
  }, [flushPendingEdits, saveMutation]);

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
    setReloadError(null);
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
    localDirtyCountRef.current = 0;
    drafts.remove();
    setConfirmDiscardOpen(false);
    isDirtyRef.current = false;
    onDirtyChangeRef.current?.(false);
    setIsEditing(false);
    setSaveError(null);
    setReloadError(null);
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

  function handleDownloadLocalDraft(): void {
    flushPendingEdits();
    const content =
      effectiveEditing && editor && !editor.isDestroyed
        ? JSON.stringify(editor.getJSON(), null, 2)
        : draft?.content;
    if (!content) return;
    const blob = new Blob([content], { type: 'application/json;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `${page.slug.replace(/[/\\:?*"<>|]/g, '-') || 'page'}.draft.json`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    window.setTimeout(() => URL.revokeObjectURL(url), 0);
  }

  async function handleReloadLatest(): Promise<void> {
    if (isReloadingRef.current) return;
    isReloadingRef.current = true;
    setIsReloading(true);
    setReloadError(null);
    setSaveValidationMessage(null);
    if (editor && !editor.isDestroyed) {
      editor.setEditable(false, true);
    }
    try {
      const result = await onRefetchBlocks();
      setConfirmConflictReloadOpen(false);
      if (!result.ok || !result.data) {
        if (editor && !editor.isDestroyed) {
          editor.setEditable(true, true);
        }
        setReloadError(result.error ?? new Error('Reload failed'));
        return;
      }
      setSaveError(null);
      drafts.remove();
      if (editor && !editor.isDestroyed) {
        baselineRef.current = result.data;
        lastSyncedBlocksRef.current = result.data;
        const doc = blocksToDoc(result.data);
        editor.commands.setContent(doc, { emitUpdate: false });
        editor.setEditable(false, true);
        onOutlineChangeRef.current(extractOutlineFromDoc(doc));
      }
      localDirtyCountRef.current = 0;
      isDirtyRef.current = false;
      onDirtyChangeRef.current?.(false);
      setIsEditing(false);
    } finally {
      isReloadingRef.current = false;
      setIsReloading(false);
    }
  }

  const audioErrorKey = useAudioPlayerStore((s) => s.errorKey);
  const clearAudioError = useAudioPlayerStore((s) => s.clearError);
  const showEmptyReadState = !effectiveEditing && !syncFailed && blocks.length === 0;
  const conflictFailure = isConflictError(saveError);

  const headerActionsRef = useRef({
    onStartEditing: () => startEditing(),
    onCancel: handleCancelClick,
    onSave: triggerSave,
    onOpenImport: io.openImport,
    onExport: (format: PageFileFormat) => void io.handleExport(format),
  });
  useEffect(() => {
    headerActionsRef.current = {
      onStartEditing: () => startEditing(),
      onCancel: handleCancelClick,
      onSave: triggerSave,
      onOpenImport: io.openImport,
      onExport: (format: PageFileFormat) => void io.handleExport(format),
    };
  });

  useEffect(() => {
    if (!onHeaderStateChange) return;
    onHeaderStateChange({
      isEditing: effectiveEditing,
      canEdit,
      saving: saveMutation.isPending || isReloading || activeUploadsCount > 0,
      exporting: io.exporting,
      onStartEditing: () => headerActionsRef.current.onStartEditing(),
      onCancel: () => headerActionsRef.current.onCancel(),
      onSave: () => headerActionsRef.current.onSave(),
      onOpenImport: (format) => headerActionsRef.current.onOpenImport(format),
      onExport: (format) => headerActionsRef.current.onExport(format),
    });
  }, [
    onHeaderStateChange,
    effectiveEditing,
    canEdit,
    saveMutation.isPending,
    isReloading,
    activeUploadsCount,
    io.exporting,
  ]);

  useEffect(() => {
    if (!onHeaderStateChange) return;
    return () => onHeaderStateChange(null);
  }, [onHeaderStateChange]);

  const actionControls = (
    <EditorHeaderActions
      isEditing={effectiveEditing}
      canEdit={canEdit}
      saving={saveMutation.isPending || isReloading || activeUploadsCount > 0}
      exporting={io.exporting}
      menuOpen={menuOpen}
      onStartEditing={() => startEditing()}
      onCancel={handleCancelClick}
      onSave={triggerSave}
      onToggleMenu={() => setMenuOpen((o) => !o)}
      onOpenImport={io.openImport}
      onExport={(format) => void io.handleExport(format)}
    />
  );

  return (
    <div className={`flex flex-col gap-5 ${effectiveEditing ? 'pb-[45vh]' : 'pb-8'}`}>
      {onHeaderStateChange ? null : headerActionsSlot ? (
        createPortal(actionControls, headerActionsSlot)
      ) : (
        <div className="flex items-center justify-end gap-2">{actionControls}</div>
      )}

      <PageEditorBanners
        pageSlug={page.slug}
        effectiveEditing={effectiveEditing}
        canWrite={canWrite}
        canEdit={canEdit}
        blocksVerified={blocksVerified}
        syncFailed={syncFailed}
        onReloadSync={() => void onRefetchBlocks().then((result) => setSyncFailed(!result.ok))}
        draft={draft}
        draftFailed={drafts.failed}
        draftConflict={draftConflict}
        invalidDraft={invalidDraft}
        onRestoreDraft={() => startEditing(true)}
        onDiscardDraftClick={() => setConfirmDiscardOpen(true)}
        saveError={reloadError ?? saveError}
        saveValidationMessage={saveValidationMessage}
        conflictFailure={conflictFailure}
        onDownloadLocalDraft={handleDownloadLocalDraft}
        onReloadLatest={() => setConfirmConflictReloadOpen(true)}
        exportError={io.exportError}
        audioErrorKey={audioErrorKey}
        onClearAudioError={clearAudioError}
        showEmptyReadState={showEmptyReadState}
        emptyContentFallback={emptyContentFallback}
      />

      <EditorNotebookContext.Provider value={editorNotebookContextValue}>
        <div
          ref={editorContainerRef}
          onClick={handleReadClick}
          data-font-size={fontSize}
          className={`sn-editor relative ${effectiveEditing ? 'pl-11' : 'sn-editor--readonly'} ${showEmptyReadState ? 'hidden' : ''}`}
        >
          {editor && effectiveEditing && !saveMutation.isPending && !isReloading && (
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

      {confirmConflictReloadOpen && (
        <ConfirmModal
          title={t('editor.conflictReloadTitle')}
          body={t('editor.conflictReloadBody')}
          cancelLabel={t('editor.keepEditing')}
          confirmLabel={t('editor.conflictReloadConfirm')}
          confirmTone="danger"
          pending={isReloading}
          onCancel={() => {
            if (!isReloading) {
              setConfirmConflictReloadOpen(false);
            }
          }}
          onConfirm={() => void handleReloadLatest()}
        />
      )}

      {io.importFormat && canWrite && (
        <PageImportModal
          format={io.importFormat}
          pending={io.importMutation.isPending}
          error={io.importMutation.error}
          onClose={io.closeImport}
          onSubmit={(text, mode) =>
            io.importMutation.mutate({ format: io.importFormat!, text, mode })
          }
        />
      )}
    </div>
  );
}
