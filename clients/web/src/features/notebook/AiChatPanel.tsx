import { useEffect, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { streamAiChat, type AiChatMessage, type AiMode } from '@core/ai/ai-api';
import { isAbortError } from '@core/http/http-client';

const AI_MODES: readonly AiMode[] = ['read', 'write', 'manage'];

export function AiChatPanel({ pageId }: { pageId?: string | null }) {
  const t = useTranslator();
  const [messages, setMessages] = useState<AiChatMessage[]>([]);
  const [mode, setMode] = useState<AiMode>('read');
  const [input, setInput] = useState('');
  const [running, setRunning] = useState(false);
  const [toolStatus, setToolStatus] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const abortRef = useRef<AbortController | null>(null);
  const mountedRef = useRef(true);
  const endRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
      abortRef.current?.abort();
    };
  }, []);

  useEffect(() => {
    endRef.current?.scrollIntoView?.({ block: 'end' });
  }, [messages, toolStatus]);

  function dropTrailingEmptyAssistant(): void {
    setMessages((current) => {
      const last = current[current.length - 1];
      if (last?.role === 'assistant' && !last.content) {
        return current.slice(0, -1);
      }
      return current;
    });
  }

  async function submit(event: React.FormEvent): Promise<void> {
    event.preventDefault();
    const content = input.trim();
    if (!content || running) return;
    const next = [...messages, { role: 'user' as const, content }];
    setMessages([...next, { role: 'assistant', content: '' }]);
    setInput('');
    setError(null);
    setRunning(true);
    const controller = new AbortController();
    abortRef.current = controller;
    try {
      for await (const item of streamAiChat(next, { pageId, mode, signal: controller.signal })) {
        if (!mountedRef.current) return;
        switch (item.type) {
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
      <div className="min-h-0 flex-1 space-y-3 overflow-y-auto">
        {messages.length === 0 && (
          <p className="text-xs leading-relaxed text-muted">
            {pageId ? t('pages.aiPageHint') : t('pages.aiPlaceholderBody')}
          </p>
        )}
        {messages.map((message, index) => (
          <div
            key={`${index}-${message.role}`}
            className={
              message.role === 'user'
                ? 'rounded-xl bg-primary/10 p-2.5 text-xs text-ink'
                : 'rounded-xl bg-ink/5 p-2.5 text-xs leading-relaxed text-ink'
            }
          >
            {message.content || (running && index === messages.length - 1 ? '…' : '')}
          </div>
        ))}
        {toolStatus && (
          <p className="text-xs text-muted">{t('pages.aiUsingTool', { name: toolStatus })}</p>
        )}
        {error && (
          <p className="text-xs text-danger" role="alert">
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
          className="input min-h-20 resize-y text-xs"
          aria-label={t('pages.aiInputPlaceholder')}
          value={input}
          onChange={(event) => setInput(event.target.value)}
          placeholder={t('pages.aiInputPlaceholder')}
          disabled={running}
        />
        <div className="flex items-center justify-between gap-2">
          <div
            className="inline-flex rounded-lg bg-ink/5 p-0.5"
            role="radiogroup"
            aria-label={t('pages.aiModeLabel')}
          >
            {AI_MODES.map((value) => {
              const selected = mode === value;
              return (
                <button
                  key={value}
                  type="button"
                  role="radio"
                  aria-checked={selected}
                  disabled={running}
                  onClick={() => setMode(value)}
                  className={`cursor-pointer rounded-md px-2 py-1 text-[11px] font-medium transition-colors disabled:opacity-50 ${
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
              disabled={running || !input.trim()}
            >
              {t('pages.aiSend')}
            </button>
          </div>
        </div>
      </form>
    </div>
  );
}
