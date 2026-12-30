import { useCallback, useEffect, useRef, useState, type Dispatch, type RefObject, type SetStateAction } from 'react';
import {
  streamAiChat,
  type AiMode,
  type AiSessionSummaryResponse,
  type AiStreamEvent,
} from '@core/ai/ai-api';
import { describeProblem, readProblemCode } from '@core/http/api-problem';
import { isAbortError } from '@core/http/http-client';
import { useTranslator } from '@core/i18n/translator';
import type { AiRunStatus, DisplayMessage } from './AiMessageList';

function isReadOnlyTool(name: string): boolean {
  return /^(get|list|export|search)_/.test(name);
}

export interface UseAiStreamOptions {
  notebookId: string;
  pageId?: string | null;
  activeSessionId: string | null;
  activeCompacted: boolean;
  mode: AiMode;
  input: string;
  loadingSessions: boolean;
  switchingSession: boolean;
  compacting: boolean;
  mountedRef: RefObject<boolean>;
  setInput: Dispatch<SetStateAction<string>>;
  setActiveSessionId: Dispatch<SetStateAction<string | null>>;
  setActiveCompacted: Dispatch<SetStateAction<boolean>>;
  setMessages: Dispatch<SetStateAction<DisplayMessage[]>>;
  setStatus: Dispatch<SetStateAction<AiRunStatus>>;
  setError: Dispatch<SetStateAction<string | null>>;
  cancelSessionLoad: () => void;
  onMissingSession: (id: string) => void;
  refreshSessions: (signal?: AbortSignal) => Promise<AiSessionSummaryResponse[]>;
  pinToBottom: () => void;
  onWorkspaceMutated?: () => void;
}

export function useAiStream({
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
  onMissingSession,
  refreshSessions,
  pinToBottom,
  onWorkspaceMutated,
}: UseAiStreamOptions) {
  const t = useTranslator();
  const [running, setRunning] = useState(false);

  const abortRef = useRef<AbortController | null>(null);
  const pendingDeltaRef = useRef('');
  const pendingReasoningRef = useRef('');
  const hasTurnReasoningRef = useRef(false);
  const reasoningSeparatorRef = useRef(false);
  const deltaFrameRef = useRef<number | null>(null);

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
  }, [setMessages]);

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
  }, [applyPendingDeltas, mountedRef]);

  useEffect(() => {
    return () => {
      abortRef.current?.abort();
      if (deltaFrameRef.current !== null) {
        window.cancelAnimationFrame(deltaFrameRef.current);
        deltaFrameRef.current = null;
      }
    };
  }, []);

  const dropTrailingEmptyAssistant = useCallback(() => {
    setMessages((current) => {
      const last = current[current.length - 1];
      if (last?.role === 'assistant' && !last.content.trim() && !last.reasoning?.trim()) {
        return current.slice(0, -1);
      }
      return current;
    });
  }, [setMessages]);

  const applyStreamEvent = useCallback(
    (item: AiStreamEvent, userMsg: DisplayMessage, assistantMsg: DisplayMessage): boolean => {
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
      setActiveCompacted,
      setActiveSessionId,
      setError,
      setMessages,
      setStatus,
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

    pinToBottom();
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
      const code = readProblemCode(reason);
      if (code === 'ai_session_busy' || code === 'ai_session_not_found' || code === 'ai_session_compacted') {
        setMessages((current) =>
          current.filter((message) => message.id !== userMsg.id && message.id !== assistantMsg.id),
        );
        if (code === 'ai_session_not_found' && activeSessionId) onMissingSession(activeSessionId);
        setInput(input);
        setError(code === 'ai_session_compacted' ? t('pages.aiCompactedReadOnly') : describeProblem(reason, t).message);
        return;
      }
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
    mountedRef,
    notebookId,
    onMissingSession,
    pageId,
    pinToBottom,
    running,
    setError,
    setInput,
    setMessages,
    setStatus,
    switchingSession,
    t,
  ]);

  const stopRun = useCallback(() => {
    abortRef.current?.abort();
  }, []);

  return {
    running,
    sendMessage,
    stopRun,
  };
}
