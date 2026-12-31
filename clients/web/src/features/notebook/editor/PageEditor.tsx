import { useQuery } from '@tanstack/react-query';
import { EditorContent, useEditor } from '@tiptap/react';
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
import { blocksToDoc, extractOutlineFromDoc, type OutlineItem } from './block-adapter';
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
import { PageEditorBanners } from './PageEditorBanners';
import { PageImportModal } from './PageImportModal';
import { useBlockReveal } from './use-block-reveal';
import { usePageDraft } from './use-page-draft';
import { usePageEditorIo } from './use-page-editor-io';
import {
  BatchLimitError,
  describeSaveError,
  usePageEditorSave,
  type RefetchBlocksResult,
} from './use-page-editor-save';
import { useReadModeInteractions } from './use-read-mode-interactions';
import { SlashCommandMenu } from './SlashCommandMenu';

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
      refreshError={blocksQuery.isRefetchError ? describeProblem(blocksQuery.error, t).message : null}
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

interface PageEditorCanvasProps {
  userId: string | undefined;
  blocksVerified: boolean;
  refreshError: string | null;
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
  refreshError,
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
  const editorContainerRef = useRef<HTMLDivElement | null>(null);
  const baselineRef = useRef<BlockResponse[]>(blocks);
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
      if (outlineTimerRef.current !== null) {
        window.clearTimeout(outlineTimerRef.current);
      }
    };
  }, []);

  useEffect(() => {
    return () => {
      useAudioPlayerStore.getState().stopAll();
    };
  }, [page.id]);

  const [menuOpen, setMenuOpen] = useState(false);
  const closeMenu = useCallback(() => setMenuOpen(false), []);
  useDismissibleMenu(menuOpen, closeMenu, '[data-page-editor-menu]');

  const io = usePageEditorIo({
    pageId: page.id,
    pageSlug: page.slug,
    accessCode,
    blocksQueryKey,
    onCloseMenu: closeMenu,
    onPageUpdated,
  });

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

  const save = usePageEditorSave({
    editor,
    pageId: page.id,
    pageSlug: page.slug,
    blocks,
    blocksVerified,
    canWrite,
    drafts,
    baselineRef,
    isDirtyRef,
    isEditingRef,
    onOutlineChangeRef,
    onDirtyChangeRef,
    onCloseMenu: closeMenu,
    onPageUpdated,
    onRefetchBlocks,
  });

  const revealBlock = useBlockReveal({
    editor,
    editorContainerRef,
    initialRevealBlockId,
    blocks,
    onRevealHandled,
  });

  const { wordPopover, setWordPopover, footnotePopover, setFootnotePopover, handleReadClick } =
    useReadModeInteractions({
      isEditing: save.isEditing,
      accessCode,
      containerRef: editorContainerRef,
    });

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
    if (!save.isEditing) {
      isDirtyRef.current = false;
      onOutlineChangeRef.current(extractOutlineFromDoc(initialDoc));
      onDirtyChangeRef.current?.(false);
      if (editor && !editor.isDestroyed && editor.options.editable) {
        editor.setEditable(false, true);
      }
    }
  }, [initialDoc, save.isEditing, editor]);

  const editorNotebookContextValue = useMemo(
    () => ({
      notebookId: page.notebookId,
      accessCode,
      registerSaveFlush: save.registerSaveFlush,
      registerActiveUpload: save.registerActiveUpload,
      registerLocalDirty: save.registerLocalDirty,
    }),
    [
      page.notebookId,
      accessCode,
      save.registerSaveFlush,
      save.registerActiveUpload,
      save.registerLocalDirty,
    ],
  );

  const audioErrorKey = useAudioPlayerStore((s) => s.errorKey);
  const clearAudioError = useAudioPlayerStore((s) => s.clearError);
  const showEmptyReadState = !save.isEditing && !save.syncFailed && blocks.length === 0;

  const headerActionsRef = useRef({
    onStartEditing: () => save.startEditing(),
    onCancel: save.handleCancelClick,
    onSave: save.triggerSave,
    onOpenImport: io.openImport,
    onExport: (format: PageFileFormat) => void io.handleExport(format),
  });
  useEffect(() => {
    headerActionsRef.current = {
      onStartEditing: () => save.startEditing(),
      onCancel: save.handleCancelClick,
      onSave: save.triggerSave,
      onOpenImport: io.openImport,
      onExport: (format: PageFileFormat) => void io.handleExport(format),
    };
  });

  useEffect(() => {
    if (!onHeaderStateChange) return;
    onHeaderStateChange({
      isEditing: save.isEditing,
      canEdit: save.canEdit,
      saving: save.saving,
      exporting: io.exporting,
      onStartEditing: () => headerActionsRef.current.onStartEditing(),
      onCancel: () => headerActionsRef.current.onCancel(),
      onSave: () => headerActionsRef.current.onSave(),
      onOpenImport: (format) => headerActionsRef.current.onOpenImport(format),
      onExport: (format) => headerActionsRef.current.onExport(format),
    });
  }, [onHeaderStateChange, save.isEditing, save.canEdit, save.saving, io.exporting]);

  useEffect(() => {
    if (!onHeaderStateChange) return;
    return () => onHeaderStateChange(null);
  }, [onHeaderStateChange]);

  const actionControls = (
    <EditorHeaderActions
      isEditing={save.isEditing}
      canEdit={save.canEdit}
      saving={save.saving}
      exporting={io.exporting}
      menuOpen={menuOpen}
      onStartEditing={() => save.startEditing()}
      onCancel={save.handleCancelClick}
      onSave={save.triggerSave}
      onToggleMenu={() => setMenuOpen((o) => !o)}
      onOpenImport={io.openImport}
      onExport={(format) => void io.handleExport(format)}
    />
  );

  return (
    <div className={`flex flex-col gap-5 ${save.isEditing ? 'pb-[45vh]' : 'pb-8'}`}>
      {onHeaderStateChange ? null : headerActionsSlot ? (
        createPortal(actionControls, headerActionsSlot)
      ) : (
        <div className="flex items-center justify-end gap-2">{actionControls}</div>
      )}

      <PageEditorBanners
        isEditing={save.isEditing}
        canWrite={canWrite}
        canEdit={save.canEdit}
        blocksVerified={blocksVerified}
        syncErrorMessage={save.syncFailed ? t('editor.syncFailed') : refreshError}
        onReloadSync={save.handleReloadSync}
        draft={drafts.draft}
        draftFailed={drafts.failed}
        draftConflict={save.draftConflict}
        invalidDraft={save.invalidDraft}
        onRestoreDraft={() => save.startEditing(true)}
        onDiscardDraftClick={() => save.setConfirmDiscardOpen(true)}
        saveErrorMessage={describeSaveError(save.reloadError ?? save.saveError, t)}
        canDownloadDraft={save.conflictFailure || save.saveError instanceof BatchLimitError}
        conflictFailure={save.conflictFailure}
        onDownloadLocalDraft={save.handleDownloadLocalDraft}
        onReloadLatest={() => save.setConfirmConflictReloadOpen(true)}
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
          className={`sn-editor relative ${save.isEditing ? 'pl-11' : 'sn-editor--readonly'} ${showEmptyReadState ? 'hidden' : ''}`}
        >
          {editor && save.isEditing && !save.savePending && !save.isReloading && (
            <>
              <FormattingBubbleMenu editor={editor} containerRef={editorContainerRef} />
              <SlashCommandMenu editor={editor} containerRef={editorContainerRef} />
              <BlockDragHandle editor={editor} containerRef={editorContainerRef} />
            </>
          )}
          {!save.isEditing && wordPopover && (
            <WordPronunciationPopover
              target={wordPopover}
              onClose={() => setWordPopover(null)}
            />
          )}
          {!save.isEditing && footnotePopover && (
            <FootnotePopover
              target={footnotePopover}
              onClose={() => setFootnotePopover(null)}
            />
          )}
          <EditorContent editor={editor} />
        </div>
      </EditorNotebookContext.Provider>

      {save.confirmDiscardOpen && (
        <ConfirmModal
          title={t('editor.unsavedTitle')}
          body={t('editor.unsavedBody')}
          cancelLabel={t('editor.keepEditing')}
          confirmLabel={t('editor.discard')}
          onCancel={() => save.setConfirmDiscardOpen(false)}
          onConfirm={save.finishDiscard}
        />
      )}

      {save.confirmConflictReloadOpen && (
        <ConfirmModal
          title={t('editor.conflictReloadTitle')}
          body={t('editor.conflictReloadBody')}
          cancelLabel={t('editor.keepEditing')}
          confirmLabel={t('editor.conflictReloadConfirm')}
          confirmTone="danger"
          pending={save.isReloading}
          onCancel={() => {
            if (!save.isReloading) {
              save.setConfirmConflictReloadOpen(false);
            }
          }}
          onConfirm={() => void save.handleReloadLatest()}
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
