import { useCallback, useState, type Dispatch, type FormEvent, type RefObject, type SetStateAction } from 'react';
import { aiApi, type AiSessionSummaryResponse } from '@core/ai/ai-api';
import { describeProblem } from '@core/http/api-problem';
import { isAbortError } from '@core/http/http-client';
import { useTranslator } from '@core/i18n/translator';

const MAX_SESSION_TITLE_LENGTH = 120;

export interface UseAiSessionMutationsOptions {
  sessions: readonly AiSessionSummaryResponse[];
  setSessions: Dispatch<SetStateAction<AiSessionSummaryResponse[]>>;
  activeSessionId: string | null;
  running: boolean;
  compacting: boolean;
  mountedRef: RefObject<boolean>;
  refreshSessions: (signal?: AbortSignal) => Promise<AiSessionSummaryResponse[]>;
  loadSessionDetail: (sessionId: string, externalSignal?: AbortSignal) => Promise<void>;
  onSessionCleared: () => void;
}

export function useAiSessionMutations({
  sessions,
  setSessions,
  activeSessionId,
  running,
  compacting,
  mountedRef,
  refreshSessions,
  loadSessionDetail,
  onSessionCleared,
}: UseAiSessionMutationsOptions) {
  const t = useTranslator();
  const [renaming, setRenaming] = useState(false);
  const [renameDraft, setRenameDraft] = useState('');
  const [renameSaving, setRenameSaving] = useState(false);
  const [renameError, setRenameError] = useState<string | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<Pick<AiSessionSummaryResponse, 'id' | 'title'> | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const resetRenameState = useCallback(() => {
    setRenaming(false);
    setRenameError(null);
  }, []);

  const openRename = useCallback(() => {
    if (!activeSessionId || running || compacting) return;
    const current = sessions.find((s) => s.id === activeSessionId);
    setRenameDraft(current?.title ?? '');
    setRenameError(null);
    setRenaming(true);
  }, [activeSessionId, compacting, running, sessions]);

  const cancelRename = useCallback(() => {
    if (renameSaving) return;
    setRenaming(false);
    setRenameError(null);
  }, [renameSaving]);

  const updateRenameDraft = useCallback((value: string) => {
    setRenameDraft(value);
    setRenameError(null);
  }, []);

  const openDeleteConfirm = useCallback(() => {
    if (!activeSessionId || running || compacting) return;
    const title = sessions.find((session) => session.id === activeSessionId)?.title ?? '';
    setDeleteError(null);
    setDeleteTarget({ id: activeSessionId, title });
  }, [activeSessionId, compacting, running, sessions]);

  const closeDeleteConfirm = useCallback(() => {
    if (!deleting) {
      setDeleteTarget(null);
    }
  }, [deleting]);

  const submitRename = useCallback(
    async (event: FormEvent<HTMLFormElement>): Promise<void> => {
      event.preventDefault();
      if (!activeSessionId || renameSaving) return;

      const trimmed = renameDraft.trim().replace(/\r?\n/g, ' ');
      if (!trimmed) {
        setRenameError(t('pages.aiRenameEmpty'));
        return;
      }
      if (trimmed.length > MAX_SESSION_TITLE_LENGTH) {
        setRenameError(t('pages.aiRenameTooLong'));
        return;
      }

      setRenameSaving(true);
      setRenameError(null);
      try {
        const updated = await aiApi.renameSession(activeSessionId, trimmed);
        if (!mountedRef.current) return;
        setSessions((current) =>
          current.map((session) => (session.id === updated.id ? updated : session)),
        );
        setRenaming(false);
      } catch (reason) {
        if (mountedRef.current && !isAbortError(reason)) {
          setRenameError(describeProblem(reason, t).message);
        }
      } finally {
        if (mountedRef.current) {
          setRenameSaving(false);
        }
      }
    },
    [activeSessionId, mountedRef, renameDraft, renameSaving, setSessions, t],
  );

  const confirmDeleteSession = useCallback(async (): Promise<void> => {
    if (!deleteTarget || deleting) return;
    setDeleting(true);
    setDeleteError(null);
    try {
      await aiApi.deleteSession(deleteTarget.id);
      if (!mountedRef.current) return;
      setDeleteTarget(null);
      setRenaming(false);
      setRenameError(null);
      const list = await refreshSessions();
      if (!mountedRef.current) return;
      const next = list.find((s) => !s.isCompacted);
      if (next) {
        await loadSessionDetail(next.id);
      } else {
        onSessionCleared();
      }
    } catch (reason) {
      if (mountedRef.current && !isAbortError(reason)) {
        setDeleteError(describeProblem(reason, t).message);
      }
    } finally {
      if (mountedRef.current) {
        setDeleting(false);
      }
    }
  }, [
    deleteTarget,
    deleting,
    loadSessionDetail,
    mountedRef,
    onSessionCleared,
    refreshSessions,
    t,
  ]);

  return {
    renaming,
    renameDraft,
    renameSaving,
    renameError,
    deleteTarget,
    deleting,
    deleteError,
    resetRenameState,
    openRename,
    cancelRename,
    updateRenameDraft,
    openDeleteConfirm,
    closeDeleteConfirm,
    submitRename,
    confirmDeleteSession,
  };
}
