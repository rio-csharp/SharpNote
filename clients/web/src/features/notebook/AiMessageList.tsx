import { memo, type RefObject } from 'react';
import { useTranslator } from '@core/i18n/translator';
import type { AiMarkdown as Markdown } from './AiMarkdown';

function CompactionMessage({ content }: { content: string }) {
  const t = useTranslator();

  return (
    <details className="group rounded-xl border border-line-strong/40 bg-ink/3 text-xs leading-relaxed text-muted">
      <summary className="flex w-full cursor-pointer list-none items-center justify-between gap-2 rounded-xl px-2.5 py-2 text-left text-[11px] font-medium text-ink/70 select-none transition-colors hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary group-open:rounded-b-none [&::-webkit-details-marker]:hidden">
        <span className="min-w-0 flex-1">{t('pages.aiCompactedContextLabel')}</span>
        <svg
          className="h-3.5 w-3.5 shrink-0 text-muted transition-transform duration-150 group-open:rotate-180"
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
      </summary>
      <div className="border-t border-line-strong/25 px-2.5 py-2">
        <p className="whitespace-pre-wrap">{content}</p>
      </div>
    </details>
  );
}

function ReasoningBlock({ content, streaming }: { content: string; streaming: boolean }) {
  const t = useTranslator();

  return (
    <details className="group rounded-lg border border-line-strong/30 bg-ink/3 text-xs leading-relaxed text-muted">
      <summary className="flex w-full cursor-pointer list-none items-center justify-between gap-2 rounded-lg px-2 py-1.5 text-left text-[11px] font-medium text-ink/70 select-none transition-colors hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary group-open:rounded-b-none [&::-webkit-details-marker]:hidden">
        <span className="flex min-w-0 flex-1 items-center gap-1.5">
          {streaming && (
            <span
              className="h-2.5 w-2.5 shrink-0 animate-spin rounded-full border-2 border-primary/25 border-t-primary"
              aria-hidden="true"
            />
          )}
          <span className="truncate">
            {streaming ? t('pages.aiThinking') : t('pages.aiReasoningLabel')}
          </span>
        </span>
        <svg
          className="h-3.5 w-3.5 shrink-0 text-muted transition-transform duration-150 group-open:rotate-180"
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
      </summary>
      <div className="max-h-60 overflow-y-auto border-t border-line-strong/20 px-2 py-1.5">
        <p className="break-words whitespace-pre-wrap">{content}</p>
      </div>
    </details>
  );
}

export type AiRunStatus =
  | { kind: 'idle' }
  | { kind: 'thinking' }
  | { kind: 'compacting' }
  | { kind: 'tool'; name: string };

export interface DisplayMessage {
  id: string;
  role: 'user' | 'assistant';
  kind: 'message' | 'compaction';
  content: string;
  reasoning?: string;
}

interface AiMessageListProps {
  AiMarkdown: typeof Markdown | undefined;
  messages: readonly DisplayMessage[];
  status: AiRunStatus;
  activeCompacted: boolean;
  error: string | null;
  pageId?: string | null;
  listRef: RefObject<HTMLDivElement | null>;
  endRef: RefObject<HTMLDivElement | null>;
  onScroll: () => void;
}

export const AiMessageList = memo(function AiMessageList({
  messages,
  AiMarkdown,
  status,
  activeCompacted,
  error,
  pageId,
  listRef,
  endRef,
  onScroll,
}: AiMessageListProps) {
  const t = useTranslator();
  const lastMessage = messages[messages.length - 1];
  const lastHasStreamingReasoning =
    status.kind === 'thinking' &&
    lastMessage?.role === 'assistant' &&
    lastMessage.kind === 'message' &&
    Boolean(lastMessage.reasoning?.trim()) &&
    !lastMessage.content.trim();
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
          return <CompactionMessage key={message.id} content={message.content} />;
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
        const hasContent = Boolean(message.content.trim());
        const hasReasoning = Boolean(message.reasoning?.trim());
        if (!hasContent && !hasReasoning) {
          return null;
        }
        const streamingReasoning = isLast && status.kind === 'thinking' && !hasContent;
        return (
          <div
            key={message.id}
            className="space-y-2 rounded-xl bg-ink/5 p-2.5 text-xs leading-relaxed text-ink"
          >
            {hasReasoning && (
              <ReasoningBlock content={message.reasoning!} streaming={streamingReasoning} />
            )}
            {hasContent &&
              (AiMarkdown ? (
                <AiMarkdown
                  content={message.content}
                  streaming={isLast && status.kind !== 'idle'}
                />
              ) : (
                <div className="break-words whitespace-pre-wrap">{message.content}</div>
              ))}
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
      {status.kind === 'thinking' && !lastHasStreamingReasoning && (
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
