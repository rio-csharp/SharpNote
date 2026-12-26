import { useMemo } from 'react';
import type { AiMode } from '@core/ai/ai-api';
import { useTranslator } from '@core/i18n/translator';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { AiMessageList } from './AiMessageList';
import { AiSelectMenu, type MenuOption } from './AiSelectMenu';
import { useAiChat } from './use-ai-chat';

const AI_MODES: readonly AiMode[] = ['read', 'write', 'manage'];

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
  const chat = useAiChat({ notebookId, pageId, active, onWorkspaceMutated });

  const sessionOptions = useMemo<MenuOption<string>[]>(
    () => [
      { value: '', label: t('pages.aiNewSession') },
      ...chat.sessions.map((session) => ({
        value: session.id,
        label: session.title,
        badge: session.isCompacted ? t('pages.aiCompactedBadge') : undefined,
        ariaLabel: session.isCompacted
          ? `${session.title} (${t('pages.aiCompactedBadge')})`
          : session.title,
      })),
    ],
    [chat.sessions, t],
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
    () => chat.sessions.find((session) => session.id === chat.activeSessionId) ?? null,
    [chat.sessions, chat.activeSessionId],
  );
  const inputDisabled =
    chat.running || chat.loadingSessions || chat.compacting || chat.activeCompacted;

  function handleInputKeyDown(event: React.KeyboardEvent<HTMLTextAreaElement>): void {
    if (
      event.key === 'Enter' &&
      !event.shiftKey &&
      !event.nativeEvent.isComposing &&
      event.keyCode !== 229
    ) {
      event.preventDefault();
      void chat.sendMessage();
    }
  }

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-3">
      <div className="flex items-center gap-1">
        <AiSelectMenu<string>
          label={t('pages.aiSessionSelect')}
          value={chat.activeSessionId ?? ''}
          options={sessionOptions}
          onChange={(value) => void chat.handleSelectSession(value)}
          disabled={chat.running || chat.compacting || chat.renaming || chat.deleting}
          className="min-w-0 flex-1"
          buttonClassName="flex h-8 w-full cursor-pointer items-center justify-between gap-1.5 rounded-xl border border-line-strong/60 bg-surface-soft px-2.5 text-left text-xs text-ink transition-colors hover:border-primary/50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary disabled:cursor-not-allowed disabled:opacity-55"
          menuClassName="left-0 right-0 min-w-52"
        />
        <button
          type="button"
          className="btn btn--text h-8 w-7 shrink-0 p-0 text-xs"
          aria-label={t('pages.aiRenameSession')}
          title={t('pages.aiRenameSession')}
          disabled={chat.running || chat.compacting || chat.deleting || !chat.activeSessionId}
          onClick={chat.openRename}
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
          disabled={chat.running || chat.compacting || chat.deleting || !chat.activeSessionId}
          onClick={chat.openDeleteConfirm}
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
          disabled={
            chat.running ||
            chat.compacting ||
            !chat.activeSessionId ||
            chat.activeCompacted ||
            chat.messages.length === 0
          }
          onClick={() => {
            void chat.handleCompact();
          }}
        >
          {t('pages.aiCompact')}
        </button>
        <button
          type="button"
          className="btn btn--text h-8 shrink-0 px-2 text-xs"
          aria-label={t('pages.aiNewSession')}
          title={t('pages.aiNewSession')}
          disabled={chat.running || chat.loadingSessions || chat.compacting}
          onClick={chat.startNewSession}
        >
          +
        </button>
      </div>

      {chat.renaming && chat.activeSessionId && (
        <form
          onSubmit={(event) => void chat.submitRename(event)}
          className="flex flex-col gap-1.5 rounded-xl border border-line-strong/60 bg-surface-soft p-2"
        >
          <div className="flex items-center gap-1.5">
            <input
              type="text"
              autoFocus
              aria-label={t('pages.aiRenameSessionPlaceholder')}
              placeholder={t('pages.aiRenameSessionPlaceholder')}
              value={chat.renameDraft}
              disabled={chat.renameSaving}
              onChange={(event) => chat.updateRenameDraft(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === 'Escape') {
                  event.preventDefault();
                  chat.cancelRename();
                }
              }}
              className="h-7 min-w-0 flex-1 rounded-lg border border-line-strong/60 bg-card px-2 text-xs text-ink outline-none focus:border-primary focus:ring-2 focus:ring-primary/20 disabled:opacity-60"
            />
            <button
              type="submit"
              className="btn btn--tonal h-7 shrink-0 px-2 text-[11px]"
              disabled={chat.renameSaving}
            >
              {t('pages.aiRenameSave')}
            </button>
            <button
              type="button"
              className="btn btn--text h-7 shrink-0 px-2 text-[11px]"
              disabled={chat.renameSaving}
              onClick={chat.cancelRename}
            >
              {t('pages.aiRenameCancel')}
            </button>
          </div>
          {chat.renameError && (
            <p className="text-[11px] text-error" role="alert">
              {chat.renameError}
            </p>
          )}
        </form>
      )}

      <AiMessageList
        messages={chat.messages}
        AiMarkdown={chat.AiMarkdown}
        status={chat.status}
        activeCompacted={chat.activeCompacted}
        error={chat.error}
        pageId={pageId}
        listRef={chat.listRef}
        endRef={chat.endRef}
        onScroll={chat.handleListScroll}
      />

      <form
        onSubmit={(event) => {
          event.preventDefault();
          void chat.sendMessage();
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
            value={chat.input}
            onChange={(event) => chat.setInput(event.target.value)}
            onKeyDown={handleInputKeyDown}
            placeholder={t('pages.aiInputPlaceholder')}
            disabled={inputDisabled}
          />
          <div className="flex items-center justify-between gap-2">
            <AiSelectMenu<AiMode>
              label={t('pages.aiModeLabel')}
              value={chat.mode}
              options={modeOptions}
              onChange={chat.setMode}
              disabled={chat.running || chat.compacting || chat.activeCompacted}
              buttonClassName="flex h-7 cursor-pointer items-center gap-1.5 rounded-lg border border-line-strong/60 bg-ink/3 px-2 text-[11px] font-medium text-ink transition-colors hover:border-primary/50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary disabled:cursor-not-allowed disabled:opacity-55"
              menuClassName="left-0 w-36"
              menuPlacement="top"
            />
            <div className="flex items-center gap-1.5">
              {chat.running && (
                <button
                  type="button"
                  className="btn btn--text h-8 px-2 text-xs"
                  onClick={chat.stopRun}
                >
                  {t('pages.aiStop')}
                </button>
              )}
              <button
                type="submit"
                className="btn btn--tonal h-8 px-3 text-xs"
                disabled={inputDisabled || !chat.input.trim()}
              >
                {t('pages.aiSend')}
              </button>
            </div>
          </div>
        </div>
      </form>

      {chat.confirmDeleteOpen && chat.activeSessionId && (
        <ConfirmModal
          title={t('pages.aiDeleteSessionTitle')}
          body={t('pages.aiDeleteSessionBody', { title: activeSession?.title ?? '' })}
          cancelLabel={t('pages.aiRenameCancel')}
          confirmLabel={t('pages.aiDeleteSession')}
          confirmTone="danger"
          pending={chat.deleting}
          error={
            chat.deleteError ? (
              <p className="text-xs text-error" role="alert">
                {chat.deleteError}
              </p>
            ) : null
          }
          onCancel={chat.closeDeleteConfirm}
          onConfirm={() => void chat.confirmDeleteSession()}
        />
      )}
    </div>
  );
}
