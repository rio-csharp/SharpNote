import { onlineManager, useMutation } from '@tanstack/react-query';
import { history } from '@tiptap/pm/history';
import type { Editor } from '@tiptap/react';
import { useCallback, useEffect, useRef, useState, type RefObject } from 'react';
import { blockApi, type BlockResponse } from '@core/blocks/block-api';
import { describeProblem, readProblemCode } from '@core/http/api-problem';
import { HttpError } from '@core/http/http-error';
import type { TranslateFn } from '@core/i18n/translator';
import { useAudioPlayerStore } from '@core/media/audio-player-store';
import { downloadBlob } from '@core/ui/download-blob';
import {
  blocksToDoc,
  docToFlatBlocks,
  extractOutlineFromDoc,
  isGuid,
  serializeDraftForDownload,
  type OutlineItem,
} from './block-adapter';
import { diffBlocksToOps, hasBlockChanges, MaxBlockDepthError } from './block-diff';
import { draftBaseline, type usePageDraft } from './use-page-draft';

const MAX_OPS_PER_BATCH = 500;
const historyKey = history().spec.key;

function resetEditHistory(editor: Editor): void {
  const state = editor.state;
  const undoRedo = historyKey?.get(state);
  if (!undoRedo) return;
  const withoutHistory = state.reconfigure({
    plugins: state.plugins.filter((plugin) => plugin !== undoRedo),
  });
  editor.view.updateState(withoutHistory.reconfigure({ plugins: state.plugins }));
}

export class BatchLimitError extends Error {
  readonly count: number;

  constructor(count: number) {
    super(`Batch contains ${count} operations; maximum is ${MAX_OPS_PER_BATCH}.`);
    this.count = count;
  }
}

export function describeSaveError(error: unknown, t: TranslateFn): string | null {
  if (error === null) return null;
  if (error instanceof BatchLimitError) {
    return t('editor.tooManyOps', { count: error.count, limit: MAX_OPS_PER_BATCH });
  }
  if (error instanceof MaxBlockDepthError) return t('problem.blockMaxDepthExceeded');
  return describeProblem(error, t).message;
}

function isConflictError(error: unknown): boolean {
  if (!(error instanceof HttpError)) return false;
  if (error.status === 409) return true;
  if (error.status !== 404) return false;
  const code = readProblemCode(error);
  return code === 'block_not_found' || code === 'block_parent_not_found' || code === 'block_after_not_found';
}

function showReadOnlyDocument(
  editor: Editor,
  blocks: readonly BlockResponse[],
  onOutlineChange: (items: OutlineItem[]) => void,
): void {
  const doc = blocksToDoc(blocks);
  editor.commands.setContent(doc, { emitUpdate: false });
  editor.setEditable(false, true);
  onOutlineChange(extractOutlineFromDoc(doc));
}

export interface RefetchBlocksResult {
  ok: boolean;
  data: BlockResponse[] | null;
  error: unknown;
}

export interface UsePageEditorSaveOptions {
  editor: Editor | null;
  pageId: string;
  pageSlug: string;
  blocks: BlockResponse[];
  blocksVerified: boolean;
  canWrite: boolean;
  drafts: ReturnType<typeof usePageDraft>;
  baselineRef: RefObject<BlockResponse[]>;
  isDirtyRef: RefObject<boolean>;
  isEditingRef: RefObject<boolean>;
  onOutlineChangeRef: RefObject<(items: OutlineItem[]) => void>;
  onDirtyChangeRef: RefObject<((dirty: boolean) => void) | undefined>;
  onCloseMenu: () => void;
  onPageUpdated: () => void;
  onRefetchBlocks: () => Promise<RefetchBlocksResult>;
}

export function usePageEditorSave({
  editor,
  pageId,
  pageSlug,
  blocks,
  blocksVerified,
  canWrite,
  drafts,
  baselineRef,
  isDirtyRef,
  isEditingRef,
  onOutlineChangeRef,
  onDirtyChangeRef,
  onCloseMenu,
  onPageUpdated,
  onRefetchBlocks,
}: UsePageEditorSaveOptions) {
  const { draft } = drafts;
  const [isEditing, setIsEditing] = useState(false);
  const [invalidDraft, setInvalidDraft] = useState(false);
  const [saveError, setSaveError] = useState<unknown>(null);
  const [reloadError, setReloadError] = useState<unknown>(null);
  const [confirmDiscardOpen, setConfirmDiscardOpen] = useState(false);
  const [confirmConflictReloadOpen, setConfirmConflictReloadOpen] = useState(false);
  const [isReloading, setIsReloading] = useState(false);
  const [syncFailed, setSyncFailed] = useState(false);
  const [activeUploadsCount, setActiveUploadsCount] = useState(0);

  const isReloadingRef = useRef(false);
  const lastSyncedBlocksRef = useRef<BlockResponse[] | null>(blocks);
  const focusFrameRef = useRef<number | null>(null);
  const localDirtyCountRef = useRef(0);
  const activeUploadsCountRef = useRef(0);
  const saveFlushersRef = useRef<Set<() => void>>(new Set());

  const canEdit = canWrite && blocksVerified && draft === null && !syncFailed;
  const draftConflict = Boolean(draft && draft.baseline !== draftBaseline(blocks));
  const conflictFailure = isConflictError(saveError);

  useEffect(() => {
    return () => {
      if (focusFrameRef.current !== null) {
        window.cancelAnimationFrame(focusFrameRef.current);
      }
    };
  }, []);

  useEffect(() => {
    isEditingRef.current = isEditing;
    if (isEditing) {
      useAudioPlayerStore.getState().stopAll();
    }
  }, [isEditing, isEditingRef]);

  useEffect(() => {
    if (!editor || editor.isDestroyed || isEditing) {
      return;
    }
    if (lastSyncedBlocksRef.current === blocks) {
      return;
    }
    lastSyncedBlocksRef.current = blocks;
    baselineRef.current = blocks;
    showReadOnlyDocument(editor, blocks, onOutlineChangeRef.current);
  }, [editor, blocks, isEditing, baselineRef, onOutlineChangeRef]);

  const hasUnsavedChanges = useCallback((): boolean => {
    if (!isEditing || !editor || editor.isDestroyed) return false;
    if (localDirtyCountRef.current > 0) return true;
    const flat = docToFlatBlocks(editor.getJSON());
    return hasBlockChanges(baselineRef.current, flat);
  }, [isEditing, editor, baselineRef]);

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

      const submitted = editor.state.doc;
      const flat = docToFlatBlocks(editor.getJSON());
      const ops = diffBlocksToOps(baselineRef.current, flat);

      if (ops.length > MAX_OPS_PER_BATCH) {
        throw new BatchLimitError(ops.length);
      }

      if (ops.length === 0) return;

      try {
        await blockApi.applyBatch(pageId, { ops });
        return undefined;
      } catch (error) {
        if (!(error instanceof HttpError) || error.status !== 0) throw error;
        if (editor.isDestroyed || !onlineManager.isOnline()) throw error;

        const latest = await onRefetchBlocks();
        if (editor.isDestroyed || !latest.ok || !latest.data || hasBlockChanges(latest.data, flat)) throw error;
        if (editor.state.doc !== submitted) {
          baselineRef.current = latest.data;
          drafts.schedule(editor, latest.data);
          throw error;
        }
        return latest;
      }
    },
    onMutate: () => {
      drafts.flush();
      setSaveError(null);
      setReloadError(null);
      if (editor && !editor.isDestroyed) {
        editor.setEditable(false, true);
      }
    },
    onSuccess: async (verified) => {
      const refreshed = verified ?? (await onRefetchBlocks());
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
      setSaveError(error);
    },
  });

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
  }, [editor, baselineRef, isDirtyRef, isEditingRef, onDirtyChangeRef]);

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

  const { isPending: savePending, mutate: mutateSave } = saveMutation;

  const triggerSave = useCallback(() => {
    if (savePending || isReloadingRef.current || activeUploadsCountRef.current > 0) {
      return;
    }
    flushPendingEdits();
    mutateSave();
  }, [flushPendingEdits, mutateSave, savePending]);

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
    resetEditHistory(editor);
    baselineRef.current = blocks;
    isDirtyRef.current = restore;
    onDirtyChangeRef.current?.(restore);
    setSaveError(null);
    setReloadError(null);
    onCloseMenu();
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
    if (editor && !editor.isDestroyed) {
      showReadOnlyDocument(editor, blocks, onOutlineChangeRef.current);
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
    let liveDoc = null;
    if (isEditing && editor && !editor.isDestroyed) {
      flushPendingEdits();
      liveDoc = editor.getJSON();
    }
    const serialized = serializeDraftForDownload(draft?.content, liveDoc, editor?.schema);
    if (!serialized) return;
    const blob = new Blob([serialized.content], { type: 'application/json;charset=utf-8' });
    const slug = pageSlug.replace(/[/\\:?*"<>|]/g, '-') || 'page';
    downloadBlob(blob, `${slug}.draft.${serialized.extension}`);
  }

  async function handleReloadLatest(): Promise<void> {
    if (isReloadingRef.current) return;
    isReloadingRef.current = true;
    setIsReloading(true);
    setReloadError(null);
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
        showReadOnlyDocument(editor, result.data, onOutlineChangeRef.current);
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

  function handleReloadSync(): void {
    void onRefetchBlocks().then((result) => {
      if (result.ok) setSyncFailed(false);
    });
  }

  return {
    isEditing,
    canEdit,
    draftConflict,
    invalidDraft,
    syncFailed,
    saveError,
    reloadError,
    conflictFailure,
    saving: saveMutation.isPending || isReloading || activeUploadsCount > 0,
    savePending: saveMutation.isPending,
    isReloading,
    confirmDiscardOpen,
    setConfirmDiscardOpen,
    confirmConflictReloadOpen,
    setConfirmConflictReloadOpen,
    registerSaveFlush,
    registerActiveUpload,
    registerLocalDirty,
    startEditing,
    finishDiscard,
    handleCancelClick,
    handleDownloadLocalDraft,
    handleReloadLatest,
    handleReloadSync,
    triggerSave,
  };
}
