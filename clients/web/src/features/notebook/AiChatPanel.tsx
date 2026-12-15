import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import {
  aiApi,
  streamAiChat,
  type AiMode,
  type AiSessionSummaryResponse,
} from '@core/ai/ai-api';
import { isAbortError } from '@core/http/http-client';
import { handleRovingKeyDown } from '@core/ui/roving-focus';

const AI_MODES: readonly AiMode[] = ['read', 'write', 'manage'];

interface DisplayMessage {
  id: string;
  role: 'user' | 'assistant';
  kind: 'message' | 'compaction';
  content: string;
}

export function AiChatPanel({
  notebookId,
  pageId,
}: {
  notebookId: string;
  pageId?: string | null;
}) {
  const t = useTranslator();
  const [sessions, setSessions] = useState<AiSessionSummaryResponse[]>([]);
  const [activeSessionId, setActiveSessionId] = useState<string | null>(null);
  const [activeCompacted, setActiveCompacted] = useState(false);
  const [messages, setMessages] = useState<DisplayMessage[]>([]);
  const [mode, setMode] = useState<AiMode>('read');
  const [input, setInput] = useState('');
  const [running, setRunning] = useState(false);
  const [loadingSessions, setLoadingSessions] = useState(true);
  const [compacting, setCompacting] = useState(false);
  const [toolStatus, setToolStatus] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const abortRef = useRef<AbortController | null>(null);
  const modeRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const mountedRef = useRef(true);
  const endRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
      abortRef.current?.abort();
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

  const loadSessionDetail = useCallback(async (sessionId: string, signal?: AbortSignal) => {
    const detail = await aiApi.getSession(sessionId, signal);
    if (!mountedRef.current) return;
    setActiveSessionId(detail.id);
    setActiveCompacted(detail.isCompacted);
    setMessages(
      detail.messages.map((m) => ({
        id: m.id,
        role: m.role === 'assistant' ? 'assistant' : 'user',
        kind: m.kind === 'compaction' ? 'compaction' : 'message',
        content: m.content,
      })),
    );
    setError(null);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void (async () => {
      try {
        const list = await refreshSessions(controller.signal);
        const active = list.find((s) => !s.isCompacted);
        if (active) {
          await loadSessionDetail(active.id, controller.signal);
        }
      } catch (reason) {
        if (!mountedRef.current || isAbortError(reason)) return;
        setError(reason instanceof Error ? reason.message : t('pages.aiError'));
      } finally {
        if (mountedRef.current) {
          setLoadingSessions(false);
        }
      }
    })();
    return () => controller.abort();
  }, [notebookId, refreshSessions, loadSessionDetail, t]);

  useEffect(() => {
    endRef.current?.scrollIntoView?.({ block: 'end' });
  }, [messages, toolStatus, compacting]);

  function dropTrailingEmptyAssistant(): void {
    setMessages((current) => {
      const last = current[current.length - 1];
      if (last?.role === 'assistant' && !last.content) {
        return current.slice(0, -1);
      }
      return current;
    });
  }

  function startNewSession(): void {
    if (running || compacting) return;
    setActiveSessionId(null);
    setActiveCompacted(false);
    setMessages([]);
    setError(null);
  }

  async function handleSelectSession(value: string): Promise<void> {
    if (running || compacting) return;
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
  }

  async function handleCompact(): Promise<void> {
    if (!activeSessionId || activeCompacted || running || compacting || messages.length === 0) {
      return;
    }
    setCompacting(true);
    setError(null);
    try {
      const detail = await aiApi.compactSession(notebookId, activeSessionId);
      if (!mountedRef.current) return;
      await refreshSessions();
      if (!mountedRef.current) return;
      setActiveSessionId(detail.id);
      setActiveCompacted(detail.isCompacted);
      setMessages(
        detail.messages.map((m) => ({
          id: m.id,
          role: m.role === 'assistant' ? 'assistant' : 'user',
          kind: m.kind === 'compaction' ? 'compaction' : 'message',
          content: m.content,
        })),
      );
    } catch (reason) {
      if (mountedRef.current && !isAbortError(reason)) {
        setError(reason instanceof Error ? reason.message : t('pages.aiError'));
      }
    } finally {
      if (mountedRef.current) {
        setCompacting(false);
      }
    }
  }

  async function submit(event: React.FormEvent): Promise<void> {
    event.preventDefault();
    const content = input.trim();
    if (!content || running || loadingSessions || compacting || activeCompacted) return;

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

    setMessages((current) => [...current, userMsg, assistantMsg]);
    setInput('');
    setError(null);
    setRunning(true);
    const controller = new AbortController();
    abortRef.current = controller;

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
        switch (item.type) {
          case 'session.ready':
            setActiveSessionId(item.data.sessionId);
            setActiveCompacted(false);
            break;
          case 'session.compacting':
            setCompacting(true);
            break;
          case 'session.compacted':
            setCompacting(false);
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
            break;
          case 'text.delta':
            setMessages((current) =>
              current.map((message, index) =>
                index === current.length - 1
                  ? { ...message, content: message.content + item.data.text }
                  : message,
              ),
            );
            break;
          case 'tool.started':
            setToolStatus(item.data.name);
            break;
          case 'tool.finished':
            setToolStatus(null);
            break;
          case 'run.failed':
            setError(item.data.message || t('pages.aiError'));
            dropTrailingEmptyAssistant();
            break;
          case 'run.completed':
            void refreshSessions().catch(() => undefined);
            break;
        }
      }
    } catch (reason) {
      if (!mountedRef.current) return;
      if (!isAbortError(reason)) {
        setError(reason instanceof Error ? reason.message : t('pages.aiError'));
      }
      dropTrailingEmptyAssistant();
    } finally {
      abortRef.current = null;
      if (mountedRef.current) {
        setRunning(false);
        setCompacting(false);
        setToolStatus(null);
      }
    }
  }

  function modeLabel(value: AiMode): string {
    if (value === 'write') return t('pages.aiModeWrite');
    if (value === 'manage') return t('pages.aiModeManage');
    return t('pages.aiModeRead');
  }

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-3">
      <div className="flex items-center gap-1.5">
        <select
          aria-label={t('pages.aiSessionSelect')}
          className="text-input h-8 min-w-0 flex-1 px-2.5 py-1 text-xs"
          value={activeSessionId ?? ''}
          disabled={running || compacting}
          onChange={(event) => {
            void handleSelectSession(event.target.value);
          }}
        >
          <option value="">{t('pages.aiNewSession')}</option>
          {sessions.map((session) => (
            <option key={session.id} value={session.id}>
              {session.isCompacted
                ? `${session.title} (${t('pages.aiCompactedBadge')})`
                : session.title}
            </option>
          ))}
        </select>
        <button
          type="button"
          className="btn btn--text px-2 py-1 text-xs"
          disabled={running || compacting || !activeSessionId || activeCompacted || messages.length === 0}
          onClick={() => {
            void handleCompact();
          }}
        >
          {t('pages.aiCompact')}
        </button>
        <button
          type="button"
          className="btn btn--text px-2 py-1 text-xs"
          aria-label={t('pages.aiNewSession')}
          title={t('pages.aiNewSession')}
          disabled={running || loadingSessions || compacting}
          onClick={startNewSession}
        >
          +
        </button>
      </div>

      <div className="min-h-0 flex-1 space-y-3 overflow-y-auto">
        {messages.length === 0 && (
          <p className="text-xs leading-relaxed text-muted">
            {pageId ? t('pages.aiPageHint') : t('pages.aiPlaceholderBody')}
          </p>
        )}
        {messages.map((message, index) =>
          message.kind === 'compaction' ? (
            <div
              key={message.id}
              className="rounded-xl border border-line-strong/40 bg-ink/3 p-2.5 text-xs leading-relaxed text-muted"
            >
              <p className="mb-1 text-[11px] font-medium text-ink/70">
                {t('pages.aiCompactedContextLabel')}
              </p>
              <p className="whitespace-pre-wrap">{message.content}</p>
            </div>
          ) : (
            <div
              key={message.id}
              className={
                message.role === 'user'
                  ? 'rounded-xl bg-primary/10 p-2.5 text-xs whitespace-pre-wrap text-ink'
                  : 'rounded-xl bg-ink/5 p-2.5 text-xs leading-relaxed whitespace-pre-wrap text-ink'
              }
            >
              {message.content || (running && index === messages.length - 1 ? '…' : '')}
            </div>
          ),
        )}
        {compacting && <p className="text-xs text-muted">{t('pages.aiCompacting')}</p>}
        {toolStatus && (
          <p className="text-xs text-muted">{t('pages.aiUsingTool', { name: toolStatus })}</p>
        )}
        {activeCompacted && (
          <p className="rounded-lg bg-ink/5 p-2 text-xs text-muted">
            {t('pages.aiCompactedReadOnly')}
          </p>
        )}
        {error && (
          <p className="text-xs text-error" role="alert">
            {error}
          </p>
        )}
        <div ref={endRef} />
      </div>

      <form
        className="flex flex-col gap-2"
        onSubmit={(event) => {
          void submit(event);
        }}
      >
        <textarea
          className="text-input h-auto min-h-20 resize-y py-2 text-xs"
          aria-label={t('pages.aiInputPlaceholder')}
          value={input}
          onChange={(event) => setInput(event.target.value)}
          placeholder={t('pages.aiInputPlaceholder')}
          disabled={running || loadingSessions || compacting || activeCompacted}
        />
        <div className="flex items-center justify-between gap-2">
          <div
            className="inline-flex rounded-lg bg-ink/5 p-0.5"
            role="radiogroup"
            aria-label={t('pages.aiModeLabel')}
          >
            {AI_MODES.map((value, index) => {
              const selected = mode === value;
              return (
                <button
                  key={value}
                  ref={(el) => {
                    modeRefs.current[index] = el;
                  }}
                  type="button"
                  role="radio"
                  aria-checked={selected}
                  tabIndex={selected ? 0 : -1}
                  disabled={running || compacting || activeCompacted}
                  onClick={() => setMode(value)}
                  onKeyDown={(event) =>
                    handleRovingKeyDown(event, AI_MODES.length, index, (next) => {
                      const nextMode = AI_MODES[next];
                      if (nextMode) {
                        setMode(nextMode);
                        modeRefs.current[next]?.focus();
                      }
                    })
                  }
                  className={`cursor-pointer rounded-md px-2 py-1 text-[11px] font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary disabled:opacity-50 ${
                    selected ? 'bg-surface text-primary shadow-xs' : 'text-muted hover:text-ink'
                  }`}
                >
                  {modeLabel(value)}
                </button>
              );
            })}
          </div>
          <div className="flex justify-end gap-2">
            {running && (
              <button
                type="button"
                className="btn btn--text text-xs"
                onClick={() => abortRef.current?.abort()}
              >
                {t('pages.aiStop')}
              </button>
            )}
            <button
              type="submit"
              className="btn btn--tonal text-xs"
              disabled={running || loadingSessions || compacting || activeCompacted || !input.trim()}
            >
              {t('pages.aiSend')}
            </button>
          </div>
        </div>
      </form>
    </div>
  );
}
