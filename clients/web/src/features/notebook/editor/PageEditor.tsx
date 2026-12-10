import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { EditorContent, useEditor } from '@tiptap/react';
import 'katex/dist/katex.min.css';
import {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type MouseEvent as ReactMouseEvent,
} from 'react';
import { createPortal } from 'react-dom';
import {
  blockApi,
  type BlockResponse,
  type MarkdownImportMode,
} from '@core/blocks/block-api';
import { describeProblem } from '@core/http/api-problem';
import { HttpError } from '@core/http/http-error';
import { translate, useTranslator } from '@core/i18n/translator';
import type { PageDetail } from '@core/pages/page-api';
import { Modal } from '@core/ui/Modal';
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
import { FormattingBubbleMenu } from './FormattingBubbleMenu';
import { MarkdownImportModal } from './MarkdownImportModal';
import { SlashCommandMenu } from './SlashCommandMenu';

const MAX_OPS_PER_BATCH = 500;
const OUTLINE_DEBOUNCE_MS = 180;

export interface PageEditorProps {
  page: PageDetail;
  accessCode: string | null;
  canWrite: boolean;
  headerActionsSlot?: HTMLElement | null;
  onPageUpdated: () => void;
  onOutlineChange: (items: OutlineItem[]) => void;
  onDirtyChange?: (dirty: boolean) => void;
}

function isConflictError(error: unknown): boolean {
  return error instanceof HttpError && error.status === 409;
}

export function PageEditor({
  page,
  accessCode,
  canWrite,
  headerActionsSlot = null,
  onPageUpdated,
  onOutlineChange,
  onDirtyChange,
}: PageEditorProps) {
  const t = useTranslator();
  const blocksQueryKey = useMemo(
    () => ['pages', page.id, 'blocks', accessCode] as const,
    [page.id, accessCode],
  );

  const blocksQuery = useQuery({
    queryKey: blocksQueryKey,
    queryFn: ({ signal }) => blockApi.list(page.id, accessCode, signal),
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
        <button
          className="btn btn--tonal"
          type="button"
          onClick={() => void blocksQuery.refetch()}
        >
          {t('notebooks.retry')}
        </button>
      </div>
    );
  }

  return (
    <PageEditorCanvas
      page={page}
      blocks={blocksQuery.data ?? []}
      blocksQueryKey={blocksQueryKey}
      accessCode={accessCode}
      canWrite={canWrite}
      headerActionsSlot={headerActionsSlot}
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
  page: PageDetail;
  blocks: BlockResponse[];
  blocksQueryKey: readonly unknown[];
  accessCode: string | null;
  canWrite: boolean;
  headerActionsSlot: HTMLElement | null;
  onPageUpdated: () => void;
  onOutlineChange: (items: OutlineItem[]) => void;
  onDirtyChange?: (dirty: boolean) => void;
  onRefetchBlocks: () => Promise<RefetchBlocksResult>;
}

function PageEditorCanvas({
  page,
  blocks,
  blocksQueryKey,
  accessCode,
  canWrite,
  headerActionsSlot,
  onPageUpdated,
  onOutlineChange,
  onDirtyChange,
  onRefetchBlocks,
}: PageEditorCanvasProps) {
  const t = useTranslator();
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
  const [importOpen, setImportOpen] = useState(false);
  const [exporting, setExporting] = useState(false);

  const effectiveEditing = isEditing && !page.isArchived;

  useEffect(() => {
    isEditingRef.current = effectiveEditing;
  }, [effectiveEditing]);

  const canEdit = canWrite && !page.isArchived;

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
      onUpdate: ({ editor: instance }) => {
        if (instance.isDestroyed) return;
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

  useEffect(() => {
    if (!menuOpen) return;
    const onDocClick = (event: MouseEvent) => {
      if (event.target instanceof Element && !event.target.closest('[data-page-editor-menu]')) {
        setMenuOpen(false);
      }
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setMenuOpen(false);
      }
    };
    document.addEventListener('click', onDocClick);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('click', onDocClick);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [menuOpen]);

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
      setSaveError(null);
      setSaveValidationMessage(null);
      if (editor && !editor.isDestroyed) {
        editor.setEditable(false, true);
      }
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: blocksQueryKey });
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
    mutationFn: (payload: { markdown: string; mode: MarkdownImportMode }) =>
      blockApi.importMarkdown(page.id, payload),
    onSuccess: (importedBlocks) => {
      queryClient.setQueryData(blocksQueryKey, importedBlocks);
      setImportOpen(false);
      onPageUpdated();
    },
  });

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

  function startEditing(): void {
    if (!canEdit || !editor || editor.isDestroyed) return;
    baselineRef.current = blocks;
    isDirtyRef.current = false;
    onDirtyChangeRef.current?.(false);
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

  async function handleExportMarkdown(): Promise<void> {
    setMenuOpen(false);
    setExportError(null);
    setExporting(true);
    try {
      const markdown = await blockApi.exportMarkdown(page.id, accessCode);
      const blob = new Blob([markdown], { type: 'text/markdown;charset=utf-8' });
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `${page.slug || 'page'}.md`;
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
    const fnRef = event.target.closest('sup[data-footnote-ref]');
    if (!fnRef) return;
    const id = fnRef.getAttribute('data-footnote-ref');
    if (!id) return;
    const target = editorContainerRef.current?.querySelector(
      `[data-footnote-id="${CSS.escape(id)}"]`,
    );
    target?.scrollIntoView({ behavior: 'smooth', block: 'center' });
  }

  const showEmptyReadState = !effectiveEditing && blocks.length === 0;
  const conflictFailure = isConflictError(saveError);

  const actionControls = (
    <div className="flex shrink-0 items-center gap-1">
      {effectiveEditing ? (
        <>
          <button
            type="button"
            className="btn btn--text h-8 px-2.5 text-xs"
            disabled={saveMutation.isPending}
            onClick={handleCancelClick}
          >
            {t('editor.cancel')}
          </button>
          <button
            type="button"
            className="btn btn--filled h-8 px-3 text-xs"
            disabled={saveMutation.isPending}
            onClick={triggerSave}
          >
            {saveMutation.isPending ? t('editor.saving') : t('editor.save')}
          </button>
        </>
      ) : (
        <>
          {canEdit && (
            <button
              type="button"
              className="btn btn--tonal h-8 px-3 text-xs"
              onClick={startEditing}
            >
              {t('editor.edit')}
            </button>
          )}

          <div className="relative" data-page-editor-menu>
            <button
              type="button"
              className="btn btn--icon h-8 w-8"
              aria-label={t('editor.moreActions')}
              aria-expanded={menuOpen}
              aria-haspopup="menu"
              disabled={exporting}
              onClick={() => setMenuOpen((o) => !o)}
            >
              <svg
                className="h-4 w-4"
                viewBox="0 0 24 24"
                fill="currentColor"
                aria-hidden="true"
              >
                <circle cx="5" cy="12" r="1.8" />
                <circle cx="12" cy="12" r="1.8" />
                <circle cx="19" cy="12" r="1.8" />
              </svg>
            </button>

            {menuOpen && (
              <div
                role="menu"
                className="menu-pop absolute top-10 right-0 z-30 w-48 rounded-2xl border border-line-strong/35 bg-elevated p-1.5 shadow-xl backdrop-blur-md"
              >
                {canEdit && (
                  <button
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setMenuOpen(false);
                      importMutation.reset();
                      setImportOpen(true);
                    }}
                    className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6"
                  >
                    {t('editor.importMarkdown')}
                  </button>
                )}
                <button
                  type="button"
                  role="menuitem"
                  onClick={() => void handleExportMarkdown()}
                  className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6"
                >
                  {t('editor.exportMarkdown')}
                </button>
              </div>
            )}
          </div>
        </>
      )}
    </div>
  );

  return (
    <div className={`flex flex-col gap-5 ${effectiveEditing ? 'pb-[45vh]' : 'pb-24'}`}>
      {headerActionsSlot ? (
        createPortal(actionControls, headerActionsSlot)
      ) : (
        <div className="flex items-center justify-end gap-2">
          {page.isArchived && (
            <span className="rounded-full bg-ink/8 px-2.5 py-0.5 text-xs font-medium text-muted">
              {t('editor.archivedReadOnly')}
            </span>
          )}
          {actionControls}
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

      {showEmptyReadState && (
        <div className="flex flex-col items-center gap-2 rounded-2xl border border-dashed border-line-strong/40 bg-card/45 px-6 py-14 text-center">
          <p className="text-sm font-medium text-ink">{t('editor.emptyDocument')}</p>
          {canEdit && <p className="text-xs text-muted">{t('editor.emptyDocumentHint')}</p>}
        </div>
      )}

      <div
        ref={editorContainerRef}
        onClick={handleReadClick}
        className={`sn-editor relative ${effectiveEditing ? 'pl-11' : ''} ${showEmptyReadState ? 'hidden' : ''}`}
      >
        {editor && effectiveEditing && !saveMutation.isPending && (
          <>
            <FormattingBubbleMenu editor={editor} containerRef={editorContainerRef} />
            <SlashCommandMenu editor={editor} containerRef={editorContainerRef} />
            <BlockDragHandle editor={editor} containerRef={editorContainerRef} />
          </>
        )}
        <EditorContent editor={editor} />
      </div>

      {confirmDiscardOpen && (
        <Modal title={t('editor.unsavedTitle')} onClose={() => setConfirmDiscardOpen(false)}>
          <div className="flex flex-col gap-4">
            <p className="text-sm text-muted">{t('editor.unsavedBody')}</p>
            <div className="flex justify-end gap-2">
              <button
                type="button"
                className="btn btn--text"
                onClick={() => setConfirmDiscardOpen(false)}
              >
                {t('editor.keepEditing')}
              </button>
              <button type="button" className="btn btn--filled" onClick={finishDiscard}>
                {t('editor.discard')}
              </button>
            </div>
          </div>
        </Modal>
      )}

      {importOpen && (
        <MarkdownImportModal
          open={importOpen}
          pending={importMutation.isPending}
          error={importMutation.error}
          onClose={() => setImportOpen(false)}
          onSubmit={(markdown, mode) => importMutation.mutate({ markdown, mode })}
        />
      )}
    </div>
  );
}
