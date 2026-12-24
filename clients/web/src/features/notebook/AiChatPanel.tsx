import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import {
  aiApi,
  streamAiChat,
  type AiMode,
  type AiSessionSummaryResponse,
} from '@core/ai/ai-api';
import { describeProblem } from '@core/http/api-problem';
import { isAbortError } from '@core/http/http-client';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { AiMarkdown } from './AiMarkdown';

const AI_MODES: readonly AiMode[] = ['read', 'write', 'manage'];
const MAX_SESSION_TITLE_LENGTH = 120;

type AiRunStatus =
  | { kind: 'idle' }
  | { kind: 'thinking' }
  | { kind: 'compacting' }
  | { kind: 'tool'; name: string };

function isReadOnlyTool(name: string): boolean {
  return /^(get|list|export|search)_/.test(name);
}

interface DisplayMessage {
  id: string;
  role: 'user' | 'assistant';
  kind: 'message' | 'compaction';
  content: string;
}

interface MenuOption<T extends string> {
  value: T;
  label: string;
  description?: string;
  badge?: string;
  ariaLabel?: string;
}

interface SelectMenuProps<T extends string> {
  label: string;
  value: T;
  options: readonly MenuOption<T>[];
  onChange: (value: T) => void;
  disabled?: boolean;
  className?: string;
  buttonClassName: string;
  menuClassName?: string;
  menuPlacement?: 'top' | 'bottom';
}

function SelectMenu<T extends string>({
  label,
  value,
  options,
  onChange,
  disabled = false,
  className,
  buttonClassName,
  menuClassName = 'left-0 right-0 min-w-52',
  menuPlacement = 'bottom',
}: SelectMenuProps<T>) {
  const [open, setOpen] = useState(false);
  const rootRef = useRef<HTMLDivElement>(null);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const menuOpen = open && !disabled;
  useDismissibleMenu(menuOpen, () => setOpen(false), rootRef);
  const selected = options.find((option) => option.value === value);

  useEffect(() => {
    if (!menuOpen) return;
    const container = menuRef.current;
    if (!container) return;
    const target =
      container.querySelector<HTMLElement>('[role="menuitemradio"][aria-checked="true"]') ??
      container.querySelector<HTMLElement>('[role="menuitemradio"]:not([disabled])');
    target?.focus();
  }, [menuOpen]);

  return (
    <div ref={rootRef} className={`relative ${className ?? ''}`}>
      <button
        ref={buttonRef}
        type="button"
        aria-label={label}
        aria-haspopup="menu"
        aria-expanded={menuOpen}
        disabled={disabled}
        onClick={() => setOpen((current) => !current)}
        className={buttonClassName}
      >
        <span className="flex min-w-0 items-center gap-1.5">
          <span className="truncate">{selected?.label ?? ''}</span>
          {selected?.badge && (
            <span className="shrink-0 rounded-full bg-ink/8 px-1.5 py-0.5 text-[10px] text-muted">
              {selected.badge}
            </span>
          )}
        </span>
        <svg
          className={`h-3.5 w-3.5 shrink-0 text-muted transition-transform duration-150 ${menuOpen ? 'rotate-180' : ''}`}
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          strokeWidth={2}
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
        >
          <path d="m6 9 6 6 6-6" />
        </svg>
      </button>

      {menuOpen && (
        <div
          ref={menuRef}
          role="menu"
          onKeyDown={(event) =>
            handleMenuKeyDown(event, menuRef, () => {
              setOpen(false);
              buttonRef.current?.focus();
            })
          }
          className={`menu-pop absolute z-30 flex max-h-64 flex-col gap-0.5 overflow-y-auto rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md ${
            menuPlacement === 'top' ? 'bottom-full mb-1' : 'top-full mt-1'
          } ${menuClassName}`}
        >
          {options.map((option) => {
            const active = option.value === value;
            return (
              <button
                key={option.value}
                type="button"
                role="menuitemradio"
                aria-checked={active}
                aria-label={option.ariaLabel}
                onClick={() => {
                  setOpen(false);
                  onChange(option.value);
                  buttonRef.current?.focus();
                }}
                className={`flex w-full cursor-pointer items-start gap-2 rounded-lg px-2.5 py-2 text-left text-xs transition-colors hover:bg-ink/6 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary ${
                  active ? 'bg-primary/12 text-primary' : 'text-ink'
                }`}
              >
                <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                  <span className="truncate font-medium">{option.label}</span>
                  {option.description && (
                    <span className="truncate text-[10px] text-muted">{option.description}</span>
                  )}
                </span>
                {option.badge && (
                  <span className="shrink-0 rounded-full bg-ink/8 px-1.5 py-0.5 text-[10px] text-muted">
                    {option.badge}
                  </span>
                )}
                {active && (
                  <svg
                    className="mt-0.5 h-3.5 w-3.5 shrink-0"
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth={2.2}
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    aria-hidden="true"
                  >
                    <path d="m5 13 4 4L19 7" />
                  </svg>
                )}
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}

interface AiMessageListProps {
  messages: readonly DisplayMessage[];
  status: AiRunStatus;
  activeCompacted: boolean;
  error: string | null;
  pageId?: string | null;
  listRef: React.RefObject<HTMLDivElement | null>;
  endRef: React.RefObject<HTMLDivElement | null>;
  onScroll: () => void;
}

const AiMessageList = memo(function AiMessageList({
  messages,
  status,
  activeCompacted,
  error,
  pageId,
  listRef,
  endRef,
  onScroll,
}: AiMessageListProps) {
  const t = useTranslator();
  return (
    <div
      ref={listRef}
      onScroll={onScroll}
      className="min-h-0 flex-1 space-y-3 overflow-y-auto pr-0.5"
    >
      {messages.length === 0 && (
        <p className="text-xs leading-relaxed text-muted">
          {pageId ? t('pages.aiPageHint') : t('pages.aiPlaceholderBody')}
        </p>
      )}
      {messages.map((message, index) => {
        if (message.kind === 'compaction') {
          return (
            <div
              key={message.id}
              className="rounded-xl border border-line-strong/40 bg-ink/3 p-2.5 text-xs leading-relaxed text-muted"
            >
              <p className="mb-1 text-[11px] font-medium text-ink/70">
                {t('pages.aiCompactedContextLabel')}
              </p>
              <p className="whitespace-pre-wrap">{message.content}</p>
            </div>
          );
        }
        if (message.role === 'user') {
          return (
            <div
              key={message.id}
              className="rounded-xl bg-primary/10 p-2.5 text-xs whitespace-pre-wrap text-ink"
            >
              {message.content}
            </div>
          );
        }
        const isLast = index === messages.length - 1;
        if (!message.content && isLast) {
          return null;
        }
        return (
          <div
            key={message.id}
            className="rounded-xl bg-ink/5 p-2.5 text-xs leading-relaxed text-ink"
          >
            <AiMarkdown content={message.content} streaming={isLast && status.kind !== 'idle'} />
          </div>
        );
      })}
      {status.kind === 'compacting' && (
        <p className="text-xs text-muted">{t('pages.aiCompacting')}</p>
      )}
      {status.kind === 'tool' && (
        <p className="flex items-center gap-1.5 text-xs text-muted" role="status">
          <span
            className="h-3 w-3 animate-spin rounded-full border-2 border-primary/25 border-t-primary"
            aria-hidden="true"
          />
          {t('pages.aiUsingTool', { name: status.name })}
        </p>
      )}
      {status.kind === 'thinking' && (
        <p className="flex items-center gap-1.5 text-xs text-muted" role="status" aria-live="polite">
          <span
            className="h-3 w-3 animate-spin rounded-full border-2 border-primary/25 border-t-primary"
            aria-hidden="true"
          />
          {t('pages.aiThinking')}
        </p>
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
  );
});

export function AiChatPanel({
  notebookId,
  pageId,
  active = true,
  onWorkspaceMutated,
}: {
  notebookId: string;
  pageId?: string | null;
  active?: boolean;
  onWorkspaceMutated?: () => void;
}) {
  const t = useTranslator();
  const [sessions, setSessions] = useState<AiSessionSummaryResponse[]>([]);
  const [activeSessionId, setActiveSessionId] = useState<string | null>(null);
  const [activeCompacted, setActiveCompacted] = useState(false);
  const [messages, setMessages] = useState<DisplayMessage[]>([]);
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

  const flushPendingDelta = useCallback(() => {
    if (deltaFrameRef.current !== null) {
      window.cancelAnimationFrame(deltaFrameRef.current);
      deltaFrameRef.current = null;
    }
    const chunk = pendingDeltaRef.current;
    if (!chunk) return;
    pendingDeltaRef.current = '';
    setMessages((current) =>
      current.map((message, index) =>
        index === current.length - 1 ? { ...message, content: message.content + chunk } : message,
      ),
    );
  }, []);

  const scheduleDeltaFlush = useCallback(() => {
    if (deltaFrameRef.current !== null) return;
    deltaFrameRef.current = window.requestAnimationFrame(() => {
      deltaFrameRef.current = null;
      const chunk = pendingDeltaRef.current;
      if (!chunk || !mountedRef.current) return;
      pendingDeltaRef.current = '';
      setMessages((current) =>
        current.map((message, index) =>
          index === current.length - 1 ? { ...message, content: message.content + chunk } : message,
        ),
      );
    });
  }, []);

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
      setMessages(
        detail.messages.map((m) => ({
          id: m.id,
          role: m.role === 'assistant' ? 'assistant' : 'user',
          kind: m.kind === 'compaction' ? 'compaction' : 'message',
          content: m.content,
        })),
      );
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
    if (!active) return;
    stickToBottomRef.current = true;
    scrollToBottom();
    const frame = window.requestAnimationFrame(scrollToBottom);
    return () => window.cancelAnimationFrame(frame);
  }, [active, activeSessionId, scrollToBottom]);

  useEffect(() => {
    if (!active || !stickToBottomRef.current) return;
    scrollToBottom();
  }, [active, messages, status, scrollToBottom]);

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
    cancelSessionLoad();
    setActiveSessionId(null);
    setActiveCompacted(false);
    setMessages([]);
    setError(null);
    setRenaming(false);
    setRenameError(null);
  }

  function openRename(): void {
    if (!activeSessionId || running || compacting) return;
    const current = sessions.find((s) => s.id === activeSessionId);
    setRenameDraft(current?.title ?? '');
    setRenameError(null);
    setRenaming(true);
  }

  function cancelRename(): void {
    if (renameSaving) return;
    setRenaming(false);
    setRenameError(null);
  }

  async function submitRename(event: React.FormEvent<HTMLFormElement>): Promise<void> {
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
  }

  async function confirmDeleteSession(): Promise<void> {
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
  }

  async function handleSelectSession(value: string): Promise<void> {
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
  }

  async function handleCompact(): Promise<void> {
    if (!activeSessionId || activeCompacted || running || compacting || switchingSession || messages.length === 0) {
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
        setStatus({ kind: 'idle' });
      }
    }
  }

  async function sendMessage(): Promise<void> {
    const content = input.trim();
    if (!content || running || loadingSessions || switchingSession || compacting || activeCompacted) return;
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
        switch (item.type) {
          case 'session.ready':
            setActiveSessionId(item.data.sessionId);
            setActiveCompacted(false);
            break;
          case 'session.compacting':
            setStatus({ kind: 'compacting' });
            break;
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
            break;
          case 'text.delta':
            setStatus({ kind: 'idle' });
            pendingDeltaRef.current += item.data.text;
            scheduleDeltaFlush();
            break;
          case 'tool.started':
            flushPendingDelta();
            setStatus({ kind: 'tool', name: item.data.name });
            break;
          case 'tool.finished':
            flushPendingDelta();
            setStatus({ kind: 'thinking' });
            if (!item.data.isError && item.data.name && !isReadOnlyTool(item.data.name)) {
              onWorkspaceMutated?.();
            }
            break;
          case 'run.failed':
            receivedTerminalEvent = true;
            flushPendingDelta();
            setStatus({ kind: 'idle' });
            setError(item.data.message || t('pages.aiError'));
            dropTrailingEmptyAssistant();
            break;
          case 'run.completed':
            receivedTerminalEvent = true;
            flushPendingDelta();
            setStatus({ kind: 'idle' });
            if (item.data?.limitReached) {
              setMessages((current) => [
                ...current,
                {
                  id: `limit-${Date.now()}`,
                  role: 'assistant',
                  kind: 'message',
                  content: t('pages.aiLimitReached'),
                  toolNames: [],
                },
              ]);
            }
            void refreshSessions().catch(() => undefined);
            break;
        }
      }
      if (mountedRef.current && !receivedTerminalEvent) {
        flushPendingDelta();
        setError(t('pages.aiIncomplete'));
      }
    } catch (reason) {
      if (!mountedRef.current) return;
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
  }

  const sessionOptions = useMemo<MenuOption<string>[]>(
    () => [
      { value: '', label: t('pages.aiNewSession') },
      ...sessions.map((session) => ({
        value: session.id,
        label: session.title,
        badge: session.isCompacted ? t('pages.aiCompactedBadge') : undefined,
        ariaLabel: session.isCompacted
          ? `${session.title} (${t('pages.aiCompactedBadge')})`
          : session.title,
      })),
    ],
    [sessions, t],
  );

  const modeOptions = useMemo<MenuOption<AiMode>[]>(
    () =>
      AI_MODES.map((value) => ({
        value,
        label:
          value === 'write'
            ? t('pages.aiModeWrite')
            : value === 'manage'
              ? t('pages.aiModeManage')
              : t('pages.aiModeRead'),
      })),
    [t],
  );

  const activeSession = useMemo(
    () => sessions.find((session) => session.id === activeSessionId) ?? null,
    [sessions, activeSessionId],
  );
  const inputDisabled = running || loadingSessions || compacting || activeCompacted;

  function handleInputKeyDown(event: React.KeyboardEvent<HTMLTextAreaElement>): void {
    if (
      event.key === 'Enter' &&
      !event.shiftKey &&
      !event.nativeEvent.isComposing &&
      event.keyCode !== 229
    ) {
      event.preventDefault();
      void sendMessage();
    }
  }

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-3">
      <div className="flex items-center gap-1">
        <SelectMenu<string>
          label={t('pages.aiSessionSelect')}
          value={activeSessionId ?? ''}
          options={sessionOptions}
          onChange={(value) => void handleSelectSession(value)}
          disabled={running || compacting || renaming || deleting}
          className="min-w-0 flex-1"
          buttonClassName="flex h-8 w-full cursor-pointer items-center justify-between gap-1.5 rounded-xl border border-line-strong/60 bg-surface-soft px-2.5 text-left text-xs text-ink transition-colors hover:border-primary/50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary disabled:cursor-not-allowed disabled:opacity-55"
          menuClassName="left-0 right-0 min-w-52"
        />
        <button
          type="button"
          className="btn btn--text h-8 w-7 shrink-0 p-0 text-xs"
          aria-label={t('pages.aiRenameSession')}
          title={t('pages.aiRenameSession')}
          disabled={running || compacting || deleting || !activeSessionId}
          onClick={openRename}
        >
          <svg
            className="h-3.5 w-3.5"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth={2}
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
          >
            <path d="M12 20h9" />
            <path d="M16.5 3.5a2.12 2.12 0 1 1 3 3L7 19l-4 1 1-4Z" />
          </svg>
        </button>
        <button
          type="button"
          className="btn btn--text h-8 w-7 shrink-0 p-0 text-xs text-error"
          aria-label={t('pages.aiDeleteSession')}
          title={t('pages.aiDeleteSession')}
          disabled={running || compacting || deleting || !activeSessionId}
          onClick={() => {
            setDeleteError(null);
            setConfirmDeleteOpen(true);
          }}
        >
          <svg
            className="h-3.5 w-3.5"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth={2}
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
          >
            <path d="M3 6h18" />
            <path d="M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6" />
            <path d="M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2" />
          </svg>
        </button>
        <button
          type="button"
          className="btn btn--text h-8 shrink-0 px-2 text-xs"
          disabled={running || compacting || !activeSessionId || activeCompacted || messages.length === 0}
          onClick={() => {
            void handleCompact();
          }}
        >
          {t('pages.aiCompact')}
        </button>
        <button
          type="button"
          className="btn btn--text h-8 shrink-0 px-2 text-xs"
          aria-label={t('pages.aiNewSession')}
          title={t('pages.aiNewSession')}
          disabled={running || loadingSessions || compacting}
          onClick={startNewSession}
        >
          +
        </button>
      </div>

      {renaming && activeSessionId && (
        <form
          onSubmit={(event) => void submitRename(event)}
          className="flex flex-col gap-1.5 rounded-xl border border-line-strong/60 bg-surface-soft p-2"
        >
          <div className="flex items-center gap-1.5">
            <input
              type="text"
              autoFocus
              aria-label={t('pages.aiRenameSessionPlaceholder')}
              placeholder={t('pages.aiRenameSessionPlaceholder')}
              value={renameDraft}
              disabled={renameSaving}
              onChange={(event) => {
                setRenameDraft(event.target.value);
                if (renameError) setRenameError(null);
              }}
              onKeyDown={(event) => {
                if (event.key === 'Escape') {
                  event.preventDefault();
                  cancelRename();
                }
              }}
              className="h-7 min-w-0 flex-1 rounded-lg border border-line-strong/60 bg-card px-2 text-xs text-ink outline-none focus:border-primary focus:ring-2 focus:ring-primary/20 disabled:opacity-60"
            />
            <button
              type="submit"
              className="btn btn--tonal h-7 shrink-0 px-2 text-[11px]"
              disabled={renameSaving}
            >
              {t('pages.aiRenameSave')}
            </button>
            <button
              type="button"
              className="btn btn--text h-7 shrink-0 px-2 text-[11px]"
              disabled={renameSaving}
              onClick={cancelRename}
            >
              {t('pages.aiRenameCancel')}
            </button>
          </div>
          {renameError && (
            <p className="text-[11px] text-error" role="alert">
              {renameError}
            </p>
          )}
        </form>
      )}

      <AiMessageList
        messages={messages}
        status={status}
        activeCompacted={activeCompacted}
        error={error}
        pageId={pageId}
        listRef={listRef}
        endRef={endRef}
        onScroll={handleListScroll}
      />

      <form
        onSubmit={(event) => {
          event.preventDefault();
          void sendMessage();
        }}
      >
        <div
          className={`flex flex-col gap-2 rounded-2xl border border-line-strong/60 bg-surface-soft p-2 transition-colors focus-within:border-primary focus-within:bg-card focus-within:ring-3 focus-within:ring-primary/20 ${
            inputDisabled ? 'opacity-60' : ''
          }`}
        >
          <textarea
            className="min-h-16 w-full resize-y bg-transparent px-1 py-1 text-xs leading-relaxed text-ink outline-none placeholder:text-muted disabled:cursor-not-allowed"
            aria-label={t('pages.aiInputPlaceholder')}
            value={input}
            onChange={(event) => setInput(event.target.value)}
            onKeyDown={handleInputKeyDown}
            placeholder={t('pages.aiInputPlaceholder')}
            disabled={inputDisabled}
          />
          <div className="flex items-center justify-between gap-2">
            <SelectMenu<AiMode>
              label={t('pages.aiModeLabel')}
              value={mode}
              options={modeOptions}
              onChange={setMode}
              disabled={running || compacting || activeCompacted}
              buttonClassName="flex h-7 cursor-pointer items-center gap-1.5 rounded-lg border border-line-strong/60 bg-ink/3 px-2 text-[11px] font-medium text-ink transition-colors hover:border-primary/50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary disabled:cursor-not-allowed disabled:opacity-55"
              menuClassName="left-0 w-36"
              menuPlacement="top"
            />
            <div className="flex items-center gap-1.5">
              {running && (
                <button
                  type="button"
                  className="btn btn--text h-8 px-2 text-xs"
                  onClick={() => abortRef.current?.abort()}
                >
                  {t('pages.aiStop')}
                </button>
              )}
              <button
                type="submit"
                className="btn btn--tonal h-8 px-3 text-xs"
                disabled={inputDisabled || !input.trim()}
              >
                {t('pages.aiSend')}
              </button>
            </div>
          </div>
        </div>
      </form>
      {confirmDeleteOpen && activeSessionId && (
        <ConfirmModal
          title={t('pages.aiDeleteSessionTitle')}
          body={t('pages.aiDeleteSessionBody', { title: activeSession?.title ?? '' })}
          cancelLabel={t('pages.aiRenameCancel')}
          confirmLabel={t('pages.aiDeleteSession')}
          confirmTone="danger"
          pending={deleting}
          error={
            deleteError ? (
              <p className="text-xs text-error" role="alert">
                {deleteError}
              </p>
            ) : null
          }
          onCancel={() => {
            if (!deleting) setConfirmDeleteOpen(false);
          }}
          onConfirm={() => void confirmDeleteSession()}
        />
      )}
    </div>
  );
}
