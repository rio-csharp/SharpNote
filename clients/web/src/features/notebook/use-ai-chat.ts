import { useCallback, useEffect, useRef, useState } from 'react';
import {
  aiApi,
  streamAiChat,
  type AiMessageResponse,
  type AiMode,
  type AiSessionSummaryResponse,
  type AiStreamEvent,
} from '@core/ai/ai-api';
import { describeProblem } from '@core/http/api-problem';
import { isAbortError } from '@core/http/http-client';
import { translate, useTranslator } from '@core/i18n/translator';
import type * as Markdown from './AiMarkdown';
import type { AiRunStatus, DisplayMessage } from './AiMessageList';

const MAX_SESSION_TITLE_LENGTH = 120;

function isReadOnlyTool(name: string): boolean {
  return /^(get|list|export|search)_/.test(name);
}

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
  const [activeCompacted, setActiveCompacted] = useState(false);
  const [messages, setMessages] = useState<DisplayMessage[]>([]);
  const [markdown, setMarkdown] = useState<typeof Markdown | null>(null);
  const [mode, setMode] = useState<AiMode>('read');
  const [input, setInput] = useState('');
  const [running, setRunning] = useState(false);
  const [status, setStatus] = useState<AiRunStatus>({ kind: 'idle' });
  const [loadingSessions, setLoadingSessions] = useState(true);
  const [switchingSession, setSwitchingSession] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [renaming, setRenaming] = useState(false);
  const [renameDraft, setRenameDraft] = useState('');
  const [renameSaving, setRenameSaving] = useState(false);
  const [renameError, setRenameError] = useState<string | null>(null);
  const [confirmDeleteOpen, setConfirmDeleteOpen] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const compacting = status.kind === 'compacting';
  const abortRef = useRef<AbortController | null>(null);
  const sessionLoadAbortRef = useRef<AbortController | null>(null);
  const sessionLoadSeqRef = useRef(0);
  const mountedRef = useRef(true);
  const listRef = useRef<HTMLDivElement | null>(null);
  const endRef = useRef<HTMLDivElement | null>(null);
  const stickToBottomRef = useRef(true);
  const pendingDeltaRef = useRef('');
  const pendingReasoningRef = useRef('');
  const hasTurnReasoningRef = useRef(false);
  const reasoningSeparatorRef = useRef(false);
  const deltaFrameRef = useRef<number | null>(null);

  const scrollToBottom = useCallback(() => {
    const list = listRef.current;
    if (list) {
      list.scrollTop = list.scrollHeight;
    }
    endRef.current?.scrollIntoView?.({ block: 'end' });
  }, []);

  const handleListScroll = useCallback(() => {
    const list = listRef.current;
    if (!list) return;
    const distance = list.scrollHeight - list.scrollTop - list.clientHeight;
    stickToBottomRef.current = distance <= 32;
  }, []);

  const applyPendingDeltas = useCallback(() => {
    const textChunk = pendingDeltaRef.current;
    const reasoningChunk = pendingReasoningRef.current;
    if (!textChunk && !reasoningChunk) return;
    pendingDeltaRef.current = '';
    pendingReasoningRef.current = '';
    setMessages((current) =>
      current.map((message, index) =>
        index === current.length - 1
          ? {
              ...message,
              ...(textChunk ? { content: message.content + textChunk } : {}),
              ...(reasoningChunk
                ? { reasoning: (message.reasoning ?? '') + reasoningChunk }
                : {}),
            }
          : message,
      ),
    );
  }, []);

  const flushPendingDelta = useCallback(() => {
    if (deltaFrameRef.current !== null) {
      window.cancelAnimationFrame(deltaFrameRef.current);
      deltaFrameRef.current = null;
    }
    applyPendingDeltas();
  }, [applyPendingDeltas]);

  const scheduleDeltaFlush = useCallback(() => {
    if (deltaFrameRef.current !== null) return;
    deltaFrameRef.current = window.requestAnimationFrame(() => {
      deltaFrameRef.current = null;
      if (!mountedRef.current) return;
      applyPendingDeltas();
    });
  }, [applyPendingDeltas]);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
      abortRef.current?.abort();
      sessionLoadAbortRef.current?.abort();
      sessionLoadSeqRef.current += 1;
      if (deltaFrameRef.current !== null) {
        window.cancelAnimationFrame(deltaFrameRef.current);
        deltaFrameRef.current = null;
      }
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
      setActiveSessionId(detail.id);
      setActiveCompacted(detail.isCompacted);
      setMessages(toDisplayMessages(detail.messages));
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
  }, []);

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

  useEffect(() => {
    if (!active) return;
    stickToBottomRef.current = true;
    scrollToBottom();
    const frame = window.requestAnimationFrame(scrollToBottom);
    return () => window.cancelAnimationFrame(frame);
  }, [active, activeSessionId, scrollToBottom]);

  useEffect(() => {
    if (!active || !stickToBottomRef.current) return;
    scrollToBottom();
  }, [active, messages, status, markdown, scrollToBottom]);

  const dropTrailingEmptyAssistant = useCallback(() => {
    setMessages((current) => {
      const last = current[current.length - 1];
      if (last?.role === 'assistant' && !last.content.trim() && !last.reasoning?.trim()) {
        return current.slice(0, -1);
      }
      return current;
    });
  }, []);

  const startNewSession = useCallback(() => {
    if (running || compacting) return;
    cancelSessionLoad();
    setActiveSessionId(null);
    setActiveCompacted(false);
    setMessages([]);
    setError(null);
    setRenaming(false);
    setRenameError(null);
  }, [cancelSessionLoad, compacting, running]);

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
    setDeleteError(null);
    setConfirmDeleteOpen(true);
  }, []);

  const closeDeleteConfirm = useCallback(() => {
    if (!deleting) {
      setConfirmDeleteOpen(false);
    }
  }, [deleting]);

  const submitRename = useCallback(
    async (event: React.FormEvent<HTMLFormElement>): Promise<void> => {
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
    [activeSessionId, renameDraft, renameSaving, t],
  );

  const confirmDeleteSession = useCallback(async (): Promise<void> => {
    if (!activeSessionId || deleting) return;
    const targetId = activeSessionId;
    setDeleting(true);
    setDeleteError(null);
    try {
      await aiApi.deleteSession(targetId);
      if (!mountedRef.current) return;
      setConfirmDeleteOpen(false);
      setRenaming(false);
      setRenameError(null);
      const list = await refreshSessions();
      if (!mountedRef.current) return;
      const next = list.find((s) => !s.isCompacted);
      if (next) {
        await loadSessionDetail(next.id);
      } else {
        setActiveSessionId(null);
        setActiveCompacted(false);
        setMessages([]);
        setError(null);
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
  }, [activeSessionId, deleting, loadSessionDetail, refreshSessions, t]);

  const handleSelectSession = useCallback(
    async (value: string): Promise<void> => {
      if (running || compacting) return;
      setRenaming(false);
      setRenameError(null);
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
    [compacting, loadSessionDetail, running, startNewSession, t],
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
      setActiveSessionId(detail.id);
      setActiveCompacted(detail.isCompacted);
      setMessages(toDisplayMessages(detail.messages));
    } catch (reason) {
      if (mountedRef.current && !isAbortError(reason)) {
        setError(reason instanceof Error ? reason.message : t('pages.aiError'));
      }
    } finally {
      if (mountedRef.current) {
        setStatus({ kind: 'idle' });
      }
    }
  }, [
    activeCompacted,
    activeSessionId,
    compacting,
    messages.length,
    notebookId,
    refreshSessions,
    running,
    switchingSession,
    t,
  ]);

  const applyStreamEvent = useCallback(
    (
      item: AiStreamEvent,
      userMsg: DisplayMessage,
      assistantMsg: DisplayMessage,
    ): boolean => {
      switch (item.type) {
        case 'session.ready':
          setActiveSessionId(item.data.sessionId);
          setActiveCompacted(false);
          return false;
        case 'session.compacting':
          setStatus({ kind: 'compacting' });
          return false;
        case 'session.compacted':
          setStatus({ kind: 'thinking' });
          setActiveSessionId(item.data.sessionId);
          setActiveCompacted(false);
          setMessages([
            {
              id: item.data.message.id || `compacted-${Date.now()}`,
              role: 'user',
              kind: 'compaction',
              content: item.data.message.content,
            },
            userMsg,
            assistantMsg,
          ]);
          return false;
        case 'reasoning.delta':
          setStatus((prev) => (prev.kind === 'thinking' ? prev : { kind: 'thinking' }));
          if (reasoningSeparatorRef.current) {
            pendingReasoningRef.current += '\n\n';
            reasoningSeparatorRef.current = false;
          }
          hasTurnReasoningRef.current = true;
          pendingReasoningRef.current += item.data.text;
          scheduleDeltaFlush();
          return false;
        case 'text.delta':
          setStatus((prev) => (prev.kind === 'idle' ? prev : { kind: 'idle' }));
          pendingDeltaRef.current += item.data.text;
          scheduleDeltaFlush();
          return false;
        case 'tool.started':
          flushPendingDelta();
          if (hasTurnReasoningRef.current) {
            reasoningSeparatorRef.current = true;
          }
          setStatus({ kind: 'tool', name: item.data.name });
          return false;
        case 'tool.finished':
          flushPendingDelta();
          setStatus({ kind: 'thinking' });
          if (!item.data.isError && item.data.name && !isReadOnlyTool(item.data.name)) {
            onWorkspaceMutated?.();
          }
          return false;
        case 'run.failed':
          flushPendingDelta();
          setStatus({ kind: 'idle' });
          setError(item.data.message || t('pages.aiError'));
          dropTrailingEmptyAssistant();
          return true;
        case 'run.completed':
          flushPendingDelta();
          setStatus({ kind: 'idle' });
          if (item.data?.limitReached) {
            setMessages((current) => {
              const last = current[current.length - 1];
              const trimmed =
                last?.role === 'assistant' && !last.content.trim() && !last.reasoning?.trim()
                  ? current.slice(0, -1)
                  : current;
              return [
                ...trimmed,
                {
                  id: `limit-${Date.now()}`,
                  role: 'assistant',
                  kind: 'message',
                  content: t('pages.aiLimitReached'),
                },
              ];
            });
          } else {
            dropTrailingEmptyAssistant();
          }
          void refreshSessions().catch(() => undefined);
          return true;
      }
    },
    [
      dropTrailingEmptyAssistant,
      flushPendingDelta,
      onWorkspaceMutated,
      refreshSessions,
      scheduleDeltaFlush,
      t,
    ],
  );

  const sendMessage = useCallback(async (): Promise<void> => {
    const content = input.trim();
    if (!content || running || loadingSessions || switchingSession || compacting || activeCompacted) {
      return;
    }
    cancelSessionLoad();

    const userMsg: DisplayMessage = {
      id: `local-user-${Date.now()}`,
      role: 'user',
      kind: 'message',
      content,
    };
    const assistantMsg: DisplayMessage = {
      id: `local-assistant-${Date.now()}`,
      role: 'assistant',
      kind: 'message',
      content: '',
    };

    stickToBottomRef.current = true;
    hasTurnReasoningRef.current = false;
    reasoningSeparatorRef.current = false;
    setMessages((current) => [...current, userMsg, assistantMsg]);
    setInput('');
    setError(null);
    setRunning(true);
    setStatus({ kind: 'thinking' });
    const controller = new AbortController();
    abortRef.current = controller;
    let receivedTerminalEvent = false;

    try {
      for await (const item of streamAiChat({
        notebookId,
        content,
        sessionId: activeSessionId,
        pageId,
        mode,
        signal: controller.signal,
      })) {
        if (!mountedRef.current) return;
        if (applyStreamEvent(item, userMsg, assistantMsg)) {
          receivedTerminalEvent = true;
        }
      }
      if (mountedRef.current && !receivedTerminalEvent) {
        flushPendingDelta();
        dropTrailingEmptyAssistant();
        setError(t('pages.aiIncomplete'));
      }
    } catch (reason) {
      if (!mountedRef.current) return;
      flushPendingDelta();
      if (!isAbortError(reason)) {
        setError(reason instanceof Error ? reason.message : t('pages.aiError'));
      }
      dropTrailingEmptyAssistant();
    } finally {
      flushPendingDelta();
      abortRef.current = null;
      if (mountedRef.current) {
        setRunning(false);
        setStatus({ kind: 'idle' });
      }
    }
  }, [
    activeCompacted,
    activeSessionId,
    applyStreamEvent,
    cancelSessionLoad,
    compacting,
    dropTrailingEmptyAssistant,
    flushPendingDelta,
    input,
    loadingSessions,
    mode,
    notebookId,
    pageId,
    running,
    switchingSession,
    t,
  ]);

  const stopRun = useCallback(() => {
    abortRef.current?.abort();
  }, []);

  return {
    sessions,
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
    renaming,
    renameDraft,
    updateRenameDraft,
    renameSaving,
    renameError,
    confirmDeleteOpen,
    openDeleteConfirm,
    closeDeleteConfirm,
    deleting,
    deleteError,
    listRef,
    endRef,
    handleListScroll,
    startNewSession,
    openRename,
    cancelRename,
    submitRename,
    confirmDeleteSession,
    handleSelectSession,
    handleCompact,
    sendMessage,
    stopRun,
  };
}
