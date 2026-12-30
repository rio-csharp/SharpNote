import { useEffect, useRef } from 'react';
import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';
import {
  notebookApi,
  type NotebookScope,
  type NotebookSummary,
} from '@core/notebooks/notebook-api';
import type { PanelMode } from '@core/notebooks/NotebookPanel';
import { MoreVerticalIcon, NotebookBookIcon } from '@core/ui/icons';
import { handleMenuKeyDown } from '@core/ui/roving-focus';

const CARD_ACCENTS = [
  'bg-primary/14 text-primary',
  'bg-brand-1/14 text-brand-1',
  'bg-brand-2/14 text-brand-2',
  'bg-brand-3/14 text-brand-3',
] as const;

function notebookAccent(id: string): string {
  let sum = 0;
  for (let index = 0; index < id.length; index += 1) {
    sum = (sum * 31 + id.charCodeAt(index)) >>> 0;
  }
  return CARD_ACCENTS[sum % CARD_ACCENTS.length] ?? CARD_ACCENTS[0];
}

export interface NotebookCardProps {
  notebook: NotebookSummary;
  effectiveScope: NotebookScope;
  menuOpen: boolean;
  confirming: boolean;
  busy: boolean;
  formattedDate: string;
  onToggleMenu: () => void;
  onCloseMenu: () => void;
  onEdit: () => void;
  onOpenPanel: (mode: PanelMode) => void;
  onRequestPublish: () => void;
  onRequestDelete: () => void;
  onRunAction: (run: () => Promise<unknown>, evictCaches?: boolean) => void;
  onRequestConfirmation: () => void;
  onCancelConfirm: () => void;
}

export function NotebookCard({
  notebook,
  effectiveScope,
  menuOpen,
  confirming,
  busy,
  formattedDate,
  onToggleMenu,
  onCloseMenu,
  onEdit,
  onOpenPanel,
  onRequestPublish,
  onRequestDelete,
  onRunAction,
  onRequestConfirmation,
  onCancelConfirm,
}: NotebookCardProps) {
  const t = useTranslator();
  const menuButtonRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const wasOpenRef = useRef(false);

  const isMine = effectiveScope === 'mine';
  const isShared = effectiveScope === 'shared';
  const isTrash = effectiveScope === 'trash';
  const isPinned = isMine && Boolean(notebook.isPinned);
  const hasMenu = isMine || isShared || isTrash;

  useEffect(() => {
    if (menuOpen && !wasOpenRef.current) {
      const firstItem = menuRef.current?.querySelector<HTMLElement>('[role="menuitem"]');
      firstItem?.focus();
    }
    wasOpenRef.current = menuOpen;
  }, [menuOpen]);

  return (
    <li
      className={`relative flex min-w-0 flex-col rounded-2xl border border-line-strong/35 bg-card p-3 shadow-xs backdrop-blur-md transition-[transform,border-color,background-color,box-shadow] duration-200 hover:border-primary/55 hover:bg-elevated/75 hover:shadow-md sm:p-3.5 motion-safe:hover:-translate-y-0.5 ${
        menuOpen ? 'z-10' : ''
      }`}
    >
      <article className="flex h-full flex-col gap-1.5 sm:gap-2">
        <div className="flex items-center gap-2">
          <span
            className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-lg text-base ${notebookAccent(notebook.id)}`}
            aria-hidden="true"
          >
            {notebook.icon ?? <NotebookBookIcon className="h-4 w-4" />}
          </span>
          <div className="min-w-0 flex-1">
            <h3 className="truncate text-sm font-semibold tracking-tight text-ink">
              {isTrash ? (
                notebook.title
              ) : (
                <Link
                  to={`/n/${encodeURIComponent(notebook.ownerUserName)}/${encodeURIComponent(notebook.slug)}`}
                  className="outline-none after:absolute after:inset-0 focus-visible:underline"
                >
                  {notebook.title}
                </Link>
              )}
            </h3>
          </div>

          {isPinned && (
            <span
              className="shrink-0 rounded-full bg-primary/14 px-2 py-0.5 text-[11px] font-medium text-primary"
              aria-label={t('notebooks.pinned')}
            >
              {t('notebooks.pinned')}
            </span>
          )}

          {!isShared && (
            <span
              className={`shrink-0 rounded-full px-2 py-0.5 text-[11px] font-medium ${
                notebook.visibility === 'public'
                  ? 'bg-primary/14 text-primary'
                  : 'bg-ink/6 text-muted'
              }`}
            >
              {t(notebook.visibility === 'public' ? 'notebooks.public' : 'notebooks.private')}
            </span>
          )}

          {hasMenu && (
            <div data-card-menu className="relative z-10 -mt-1 -mr-1.5 shrink-0">
              <button
                ref={menuButtonRef}
                className="btn btn--icon h-8 w-8 bg-transparent"
                type="button"
                aria-haspopup="menu"
                aria-expanded={menuOpen}
                disabled={busy}
                aria-label={t('notebooks.menu')}
                onClick={onToggleMenu}
              >
                <MoreVerticalIcon className="h-5 w-5" />
              </button>

              {menuOpen && (
                <div
                  ref={menuRef}
                  className="menu-pop absolute top-full right-0 z-30 mt-1 flex min-w-48 flex-col overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md"
                  role="menu"
                  onKeyDown={(event) =>
                    handleMenuKeyDown(event, menuRef, () => {
                      onCloseMenu();
                      menuButtonRef.current?.focus();
                    })
                  }
                >
                  {isTrash ? (
                    <>
                      <button
                        className="btn btn--text w-full justify-start"
                        type="button"
                        role="menuitem"
                        disabled={busy}
                        onClick={() => onRunAction(() => notebookApi.restore(notebook.id))}
                      >
                        {t('notebooks.restore')}
                      </button>
                      <button
                        className="btn btn--text w-full justify-start text-error"
                        type="button"
                        role="menuitem"
                        disabled={busy}
                        onClick={onRequestDelete}
                      >
                        {t('notebooks.delete')}
                      </button>
                    </>
                  ) : isShared ? (
                    <button
                      className="btn btn--text w-full justify-start text-error"
                      type="button"
                      role="menuitem"
                      disabled={busy}
                      onClick={onRequestConfirmation}
                    >
                      {t('notebooks.leave')}
                    </button>
                  ) : (
                    <>
                      <button
                        className="btn btn--text w-full justify-start"
                        type="button"
                        role="menuitem"
                        disabled={busy}
                        onClick={onEdit}
                      >
                        {t('notebooks.edit')}
                      </button>
                      <button
                        className="btn btn--text w-full justify-start"
                        type="button"
                        role="menuitem"
                        disabled={busy}
                        onClick={() =>
                          onRunAction(() => notebookApi.setPin(notebook.id, !isPinned))
                        }
                      >
                        {t(isPinned ? 'notebooks.unpin' : 'notebooks.pin')}
                      </button>
                      <button
                        className="btn btn--text w-full justify-start"
                        type="button"
                        role="menuitem"
                        disabled={busy}
                        onClick={() => onOpenPanel('slug')}
                      >
                        {t('notebooks.changeSlug')}
                      </button>
                      <button
                        className="btn btn--text w-full justify-start"
                        type="button"
                        role="menuitem"
                        disabled={busy}
                        onClick={() => onOpenPanel('share')}
                      >
                        {t('notebooks.sharing')}
                      </button>
                      {notebook.visibility === 'private' && (
                        <button
                          className="btn btn--text w-full justify-start"
                          type="button"
                          role="menuitem"
                          disabled={busy}
                          onClick={() => onOpenPanel('code')}
                        >
                          {t('notebooks.accessCode')}
                        </button>
                      )}
                      {notebook.visibility === 'public' ? (
                        <button
                          className="btn btn--text w-full justify-start"
                          type="button"
                          role="menuitem"
                          disabled={busy}
                          onClick={() =>
                            onRunAction(() => notebookApi.changeVisibility(notebook.id, 'private'))
                          }
                        >
                          {t('notebooks.makePrivate')}
                        </button>
                      ) : (
                        <button
                          className="btn btn--text w-full justify-start"
                          type="button"
                          role="menuitem"
                          disabled={busy}
                          onClick={onRequestPublish}
                        >
                          {t('notebooks.makePublic')}
                        </button>
                      )}
                      <button
                        className="btn btn--text w-full justify-start text-error"
                        type="button"
                        role="menuitem"
                        disabled={busy}
                        onClick={onRequestConfirmation}
                      >
                        {t('notebooks.trash')}
                      </button>
                    </>
                  )}
                </div>
              )}
            </div>
          )}
        </div>

        <p
          className={`line-clamp-2 text-xs leading-snug wrap-break-word ${
            notebook.description ? 'text-muted/85' : 'hidden italic text-muted/60 sm:block'
          }`}
        >
          {notebook.description ?? t('notebooks.noDescription')}
        </p>

        {isTrash && (
          <p className="text-[11px] text-muted/80">{t('notebooks.trashReadHint')}</p>
        )}

        <footer className="mt-auto flex items-center justify-between gap-2 border-t border-ink/6 pt-1.5 text-[11px] text-muted/80 sm:pt-2">
          <div className="flex min-w-0 items-center gap-2">
            <span
              className="shrink-0"
              title={new Date(
                isTrash ? (notebook.trashedAtUtc ?? notebook.lastActivityAtUtc) : notebook.lastActivityAtUtc,
              ).toLocaleString()}
            >
              {isTrash
                ? t('notebooks.trashedAt', { date: formattedDate })
                : formattedDate}
            </span>
            {(effectiveScope === 'public' || isShared) && (
              <span className="truncate">
                · {t('notebooks.by', { name: notebook.ownerDisplayName })}
              </span>
            )}
          </div>
          <span className="min-w-0 truncate font-mono text-[11px] text-muted/70">
            {notebook.ownerUserName}/{notebook.slug}
          </span>
        </footer>

        {(isMine || isShared) && confirming && (
          <div className="relative z-10 flex flex-wrap items-center gap-1 border-t border-line-strong/30 pt-2">
            <span role="alert" className="px-2.5 text-sm text-error">
              {t(isShared ? 'notebooks.confirmLeave' : 'notebooks.confirmTrash')}
            </span>
            <button
              className="btn btn--filled"
              type="button"
              disabled={busy}
              onClick={() =>
                onRunAction(
                  () =>
                    isShared ? notebookApi.leaveShared(notebook.id) : notebookApi.trash(notebook.id),
                  true,
                )
              }
            >
              {t('notebooks.confirm')}
            </button>
            <button className="btn btn--text" type="button" onClick={onCancelConfirm}>
              {t('notebooks.cancel')}
            </button>
          </div>
        )}
      </article>
    </li>
  );
}
