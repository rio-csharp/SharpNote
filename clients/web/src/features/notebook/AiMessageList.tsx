import { memo, type RefObject } from 'react';
import { useTranslator } from '@core/i18n/translator';
import type { AiMarkdown as Markdown } from './AiMarkdown';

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
            {AiMarkdown ? (
              <AiMarkdown content={message.content} streaming={isLast && status.kind !== 'idle'} />
            ) : (
              <div className="break-words whitespace-pre-wrap">{message.content}</div>
            )}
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
