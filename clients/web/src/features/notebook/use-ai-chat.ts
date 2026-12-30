import { useCallback, useEffect, useRef, useState } from 'react';
import {
  aiApi,
  type AiMessageResponse,
  type AiMode,
  type AiSessionDetailResponse,
  type AiSessionSummaryResponse,
} from '@core/ai/ai-api';
import { describeProblem, readProblemCode } from '@core/http/api-problem';
import { HttpError } from '@core/http/http-error';
import { isAbortError } from '@core/http/http-client';
import { translate, useTranslator } from '@core/i18n/translator';
import type * as Markdown from './AiMarkdown';
import type { AiRunStatus, DisplayMessage } from './AiMessageList';
import { useAiSessionMutations } from './use-ai-session-mutations';
import { useAiSessionSync } from './use-ai-session-sync';
import { useAiStream } from './use-ai-stream';
import { useAutoScroll } from './use-auto-scroll';

function toDisplayMessages(items: readonly AiMessageResponse[]): DisplayMessage[] {
  const result: DisplayMessage[] = [];
  for (const m of items) {
    const role: DisplayMessage['role'] = m.role === 'assistant' ? 'assistant' : 'user';
    const kind: DisplayMessage['kind'] = m.kind === 'compaction' ? 'compaction' : 'message';
    const prev = result[result.length - 1];

    if (
      role === 'assistant' &&
      kind === 'message' &&
      prev?.role === 'assistant' &&
      prev.kind === 'message'
    ) {
      const mergedContent = [prev.content, m.content].filter((part) => part.trim()).join('\n\n');
      const mergedReasoning = [prev.reasoning, m.reasoningContent]
        .filter((part): part is string => Boolean(part?.trim()))
        .join('\n\n');
      result[result.length - 1] = {
        ...prev,
        content: mergedContent,
        ...(mergedReasoning ? { reasoning: mergedReasoning } : {}),
      };
      continue;
    }

    result.push({
      id: m.id,
      role,
      kind,
      content: m.content,
      ...(m.reasoningContent ? { reasoning: m.reasoningContent } : {}),
    });
  }
  return result;
}

interface UseAiChatOptions {
  notebookId: string;
  pageId?: string | null;
  active: boolean;
  onWorkspaceMutated?: () => void;
}

export function useAiChat({
  notebookId,
  pageId,
  active,
  onWorkspaceMutated,
}: UseAiChatOptions) {
  const t = useTranslator();
  const [sessions, setSessions] = useState<AiSessionSummaryResponse[]>([]);
  const [activeSessionId, setActiveSessionId] = useState<string | null>(null);
  const [loadedSession, setLoadedSession] = useState<AiSessionSummaryResponse | null>(null);
  const lastOffListCheck = useRef(0);
  const [activeCompacted, setActiveCompacted] = useState(false);
  const [messages, setMessages] = useState<DisplayMessage[]>([]);
  const [markdown, setMarkdown] = useState<typeof Markdown | null>(null);
  const [mode, setMode] = useState<AiMode>('read');
  const [input, setInput] = useState('');
  const [status, setStatus] = useState<AiRunStatus>({ kind: 'idle' });
  const [loadingSessions, setLoadingSessions] = useState(true);
  const [switchingSession, setSwitchingSession] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const compacting = status.kind === 'compacting';
  const sessionLoadAbortRef = useRef<AbortController | null>(null);
  const sessionLoadSeqRef = useRef(0);
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
      sessionLoadAbortRef.current?.abort();
      sessionLoadSeqRef.current += 1;
    };
  }, []);

  const refreshSessions = useCallback(
    async (signal?: AbortSignal): Promise<AiSessionSummaryResponse[]> => {
      const list = await aiApi.listSessions(notebookId, signal);
      if (mountedRef.current) {
        setSessions(list);
      }
      return list;
    },
    [notebookId],
  );

  const cancelSessionLoad = useCallback(() => {
    sessionLoadSeqRef.current += 1;
    sessionLoadAbortRef.current?.abort();
    sessionLoadAbortRef.current = null;
    if (mountedRef.current) {
      setSwitchingSession(false);
    }
  }, []);

  const applyDetail = useCallback(({ messages, ...summary }: AiSessionDetailResponse) => {
    setLoadedSession(summary);
    setActiveSessionId(summary.id);
    setActiveCompacted(summary.isCompacted);
    setMessages(toDisplayMessages(messages));
  }, []);

  const loadSessionDetail = useCallback(async (sessionId: string, externalSignal?: AbortSignal) => {
    const seq = ++sessionLoadSeqRef.current;
    sessionLoadAbortRef.current?.abort();
    const controller = new AbortController();
    sessionLoadAbortRef.current = controller;
    const onExternalAbort = () => controller.abort();
    externalSignal?.addEventListener('abort', onExternalAbort, { once: true });
    if (mountedRef.current) {
      setSwitchingSession(true);
    }
    try {
      const detail = await aiApi.getSession(sessionId, controller.signal);
      if (!mountedRef.current || seq !== sessionLoadSeqRef.current) return;
      applyDetail(detail);
      setError(null);
    } finally {
      externalSignal?.removeEventListener('abort', onExternalAbort);
      if (seq === sessionLoadSeqRef.current) {
        sessionLoadAbortRef.current = null;
        if (mountedRef.current) {
          setSwitchingSession(false);
        }
      }
    }
  }, [applyDetail]);

  useEffect(() => {
    const controller = new AbortController();
    void (async () => {
      try {
        const list = await refreshSessions(controller.signal);
        const activeSession = list.find((s) => !s.isCompacted);
        if (activeSession) {
          await loadSessionDetail(activeSession.id, controller.signal);
        }
      } catch (reason) {
        if (!mountedRef.current || isAbortError(reason)) return;
        setError(reason instanceof Error ? reason.message : translate('pages.aiError'));
      } finally {
        if (mountedRef.current) {
          setLoadingSessions(false);
        }
      }
    })();
    return () => controller.abort();
  }, [notebookId, refreshSessions, loadSessionDetail]);

  useEffect(() => {
    if (active && !markdown) {
      void import('./AiMarkdown').then(setMarkdown).catch(() => undefined);
    }
  }, [active, markdown]);

  const { listRef, endRef, handleListScroll, pinToBottom } = useAutoScroll({
    active,
    resetKey: activeSessionId,
    deps: [messages, status, markdown],
  });

  const clearSessionState = useCallback(() => {
    setLoadedSession(null);
    setActiveSessionId(null);
    setActiveCompacted(false);
    setMessages([]);
    setError(null);
  }, []);

  const handleMissingSession = useCallback((id: string) => {
    clearSessionState();
    setSessions((current) => current.filter((item) => item.id !== id));
  }, [clearSessionState]);

  const { running, sendMessage, stopRun } = useAiStream({
    notebookId,
    pageId,
    activeSessionId,
    activeCompacted,
    mode,
    input,
    loadingSessions,
    switchingSession,
    compacting,
    mountedRef,
    setInput,
    setActiveSessionId,
    setActiveCompacted,
    setMessages,
    setStatus,
    setError,
    cancelSessionLoad,
    onMissingSession: handleMissingSession,
    refreshSessions,
    pinToBottom,
    onWorkspaceMutated,
  });

  const visibleSessions = loadedSession?.id === activeSessionId && !sessions.some((s) => s.id === activeSessionId)
    ? [...sessions, loadedSession]
    : sessions;
  const mutations = useAiSessionMutations({
    sessions: visibleSessions,
    setSessions,
    activeSessionId,
    running,
    compacting,
    mountedRef,
    refreshSessions,
    loadSessionDetail,
    onSessionCleared: clearSessionState,
  });

  const canOpenFirstSession = !activeSessionId && !input && sessions.length === 0;
  const syncSessions = useCallback(
    async (signal: AbortSignal) => {
      const seq = sessionLoadSeqRef.current;
      const stale = () => signal.aborted || seq !== sessionLoadSeqRef.current;
      const list = await aiApi.listSessions(notebookId, signal);
      if (stale()) return;
      const changed = list.length !== sessions.length || list.some((item, index) =>
        item.id !== sessions[index]?.id || item.updatedAtUtc !== sessions[index]?.updatedAtUtc,
      );

      let target = list.find((item) => item.id === activeSessionId);
      if (canOpenFirstSession) {
        target = list.find((item) => !item.isCompacted);
      } else if (target?.isCompacted && !activeCompacted) {
        target = list.find((item) => item.compactedFromSessionId === activeSessionId) ?? target;
      }

      const needsHistory = target
        ? target.id !== loadedSession?.id || target.updatedAtUtc !== loadedSession.updatedAtUtc
        : sessions.some((item) => item.id === activeSessionId) ||
          loadedSession?.id !== activeSessionId ||
          Date.now() - lastOffListCheck.current >= 60_000;
      const id = target?.id ?? activeSessionId;
      if (id && needsHistory) {
        try {
          const detail = await aiApi.getSession(id, signal);
          if (stale()) return;
          applyDetail(detail);
          if (!target) lastOffListCheck.current = Date.now();
        } catch (reason) {
          if (stale()) return;
          if (id !== activeSessionId || readProblemCode(reason) !== 'ai_session_not_found') throw reason;
          clearSessionState();
          setSessions(list.filter((item) => item.id !== id));
          return;
        }
      }
      if (changed) setSessions(list);
    },
    [activeCompacted, activeSessionId, applyDetail, canOpenFirstSession, clearSessionState, loadedSession, notebookId, sessions],
  );

  useAiSessionSync(
    active,
    loadingSessions || switchingSession || running || compacting || mutations.renaming || !!mutations.deleteTarget || mutations.deleting,
    listRef,
    syncSessions,
  );

  const { resetRenameState } = mutations;

  const startNewSession = useCallback(() => {
    if (running || compacting) return;
    cancelSessionLoad();
    clearSessionState();
    resetRenameState();
  }, [cancelSessionLoad, clearSessionState, compacting, resetRenameState, running]);

  const handleSelectSession = useCallback(
    async (value: string): Promise<void> => {
      if (running || compacting) return;
      resetRenameState();
      if (!value) {
        startNewSession();
        return;
      }
      try {
        await loadSessionDetail(value);
      } catch (reason) {
        if (mountedRef.current && !isAbortError(reason)) {
          setError(reason instanceof Error ? reason.message : t('pages.aiError'));
        }
      }
    },
    [compacting, loadSessionDetail, resetRenameState, running, startNewSession, t],
  );

  const handleCompact = useCallback(async (): Promise<void> => {
    if (
      !activeSessionId ||
      activeCompacted ||
      running ||
      compacting ||
      switchingSession ||
      messages.length === 0
    ) {
      return;
    }
    setStatus({ kind: 'compacting' });
    setError(null);
    try {
      const detail = await aiApi.compactSession(notebookId, activeSessionId);
      if (!mountedRef.current) return;
      await refreshSessions();
      if (!mountedRef.current) return;
      applyDetail(detail);
    } catch (reason) {
      if (mountedRef.current && !isAbortError(reason)) {
        const fallback = reason instanceof Error ? reason.message : t('pages.aiError');
        setError(reason instanceof HttpError ? describeProblem(reason, t).message : fallback);
      }
    } finally {
      if (mountedRef.current) {
        setStatus({ kind: 'idle' });
      }
    }
  }, [
    activeCompacted,
    activeSessionId,
    applyDetail,
    compacting,
    messages.length,
    notebookId,
    refreshSessions,
    running,
    switchingSession,
    t,
  ]);

  return {
    sessions: visibleSessions,
    activeSessionId,
    activeCompacted,
    messages,
    AiMarkdown: markdown?.AiMarkdown,
    mode,
    setMode,
    input,
    setInput,
    running,
    status,
    loadingSessions,
    compacting,
    error,
    renaming: mutations.renaming,
    renameDraft: mutations.renameDraft,
    updateRenameDraft: mutations.updateRenameDraft,
    renameSaving: mutations.renameSaving,
    renameError: mutations.renameError,
    deleteTarget: mutations.deleteTarget,
    openDeleteConfirm: mutations.openDeleteConfirm,
    closeDeleteConfirm: mutations.closeDeleteConfirm,
    deleting: mutations.deleting,
    deleteError: mutations.deleteError,
    listRef,
    endRef,
    handleListScroll,
    startNewSession,
    openRename: mutations.openRename,
    cancelRename: mutations.cancelRename,
    submitRename: mutations.submitRename,
    confirmDeleteSession: mutations.confirmDeleteSession,
    handleSelectSession,
    handleCompact,
    sendMessage,
    stopRun,
  };
}
