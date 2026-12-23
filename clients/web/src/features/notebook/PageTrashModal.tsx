import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { describeProblem, readProblemCode } from '@core/http/api-problem';
import { HttpError } from '@core/http/http-error';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { pageApi, type TrashedPage } from '@core/pages/page-api';
import { Modal } from '@core/ui/Modal';

const TRASH_PAGE_SIZE = 10;

function isTransientNetworkFailure(error: unknown): boolean {
  return error instanceof HttpError && error.status === 0;
}

export interface PageTrashModalProps {
  notebookId: string;
  notebookTitle: string;
  onClose: () => void;
  onRestored: () => void;
}

interface PendingPermanentDelete {
  id: string;
  trashedAtUtc: string;
  descendantCount: number;
}

export function PageTrashModal({
  notebookId,
  notebookTitle,
  onClose,
  onRestored,
}: PageTrashModalProps) {
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const queryClient = useQueryClient();

  const [page, setPage] = useState(1);
  const [confirmDelete, setConfirmDelete] = useState<PendingPermanentDelete | null>(null);
  const [actionError, setActionError] = useState<unknown>(null);

  const trashKey = ['pages', notebookId, 'trash', page] as const;

  const trashQuery = useQuery({
    queryKey: trashKey,
    queryFn: ({ signal }) => pageApi.listTrash(notebookId, page, TRASH_PAGE_SIZE, signal),
  });

  const restoreMutation = useMutation({
    mutationFn: (id: string) => pageApi.restore(id),
    onMutate: () => {
      setActionError(null);
      setConfirmDelete(null);
    },
    onSuccess: () => {
      if (items.length <= 1 && page > 1) {
        setPage((current) => Math.max(1, current - 1));
      }
      void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'trash'] });
      onRestored();
    },
    onError: (error) => setActionError(error),
  });

  const deleteMutation = useMutation({
    mutationFn: (target: PendingPermanentDelete) =>
      pageApi.delete(target.id, target.trashedAtUtc),
    retry: false,
    onMutate: () => {
      setActionError(null);
    },
    onSuccess: () => {
      setConfirmDelete(null);
      if (items.length <= 1 && page > 1) {
        setPage((current) => Math.max(1, current - 1));
      }
      void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'trash'] });
    },
    onError: (error) => {
      setActionError(error);
      if (readProblemCode(error) === 'page_trash_entry_changed') {
        setConfirmDelete(null);
        void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'trash'] });
        return;
      }
      if (!isTransientNetworkFailure(error)) {
        setConfirmDelete(null);
      }
    },
  });

  const busy = restoreMutation.isPending || deleteMutation.isPending;
  const data = trashQuery.data ?? null;
  const items = data?.items ?? [];
  const totalPages = data?.totalPages ?? 0;
  const activeError = actionError ?? trashQuery.error;
  const failure = activeError ? describeProblem(activeError, t) : null;

  function formatDate(value: string): string {
    return new Date(value).toLocaleDateString(locale === 'zh' ? 'zh-CN' : 'en-US', {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
    });
  }

  function openConfirmDelete(item: TrashedPage): void {
    // Capture the original timestamp and descendantCount so background refetches never retarget the prompt.
    setActionError(null);
    setConfirmDelete({
      id: item.id,
      trashedAtUtc: item.trashedAtUtc,
      descendantCount: item.descendantCount,
    });
  }

  return (
    <Modal title={t('pages.trashList')} subtitle={notebookTitle} onClose={onClose}>
      <div className="flex flex-col gap-3">
        {failure && (
          <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
            {failure.message}
          </p>
        )}

        {trashQuery.isPending && !data ? (
          <p className="py-4 text-center text-sm text-muted">{t('notebooks.loading')}</p>
        ) : items.length === 0 ? (
          <p className="py-6 text-center text-sm text-muted">{t('pages.trashEmpty')}</p>
        ) : (
          <ul className="flex max-h-80 flex-col gap-1.5 overflow-y-auto">
            {items.map((item) => {
              const pendingForItem = confirmDelete?.id === item.id ? confirmDelete : null;
              return (
                <li
                  key={item.id}
                  className="flex flex-col gap-2 rounded-xl bg-ink/4 px-3 py-2.5"
                >
                  <div className="flex items-center gap-2">
                    <div className="min-w-0 flex-1">
                      <p className="flex items-center gap-1.5 truncate text-sm font-medium text-ink">
                        {item.icon && (
                          <span className="shrink-0 text-sm leading-none" aria-hidden="true">
                            {item.icon}
                          </span>
                        )}
                        <span className="truncate">{item.title}</span>
                      </p>
                      <p className="truncate text-xs text-muted">
                        {item.descendantCount === 1
                          ? `${t('pages.descendantCountOne')} · `
                          : item.descendantCount > 1
                            ? `${t('pages.descendantCount', { count: item.descendantCount })} · `
                            : ''}
                        {t('pages.trashedAt', { date: formatDate(item.trashedAtUtc) })}
                      </p>
                    </div>
                    <button
                      className="btn btn--tonal"
                      type="button"
                      disabled={busy}
                      onClick={() => restoreMutation.mutate(item.id)}
                    >
                      {t('pages.restore')}
                    </button>
                    <button
                      className="btn btn--text text-error"
                      type="button"
                      disabled={busy}
                      onClick={() => openConfirmDelete(item)}
                    >
                      {t('pages.delete')}
                    </button>
                  </div>

                  {pendingForItem && (
                    <div className="flex flex-wrap items-center gap-1.5 border-t border-line-strong/30 pt-2">
                      <span className="flex-1 text-xs text-error" role="alert">
                        {pendingForItem.descendantCount === 1
                          ? t('pages.confirmDeleteBranchOne')
                          : pendingForItem.descendantCount > 1
                            ? t('pages.confirmDeleteBranch', {
                                count: pendingForItem.descendantCount,
                              })
                            : t('pages.confirmDeleteSingle')}
                      </span>
                      <button
                        className="btn btn--filled"
                        type="button"
                        disabled={busy}
                        onClick={() => deleteMutation.mutate(pendingForItem)}
                      >
                        {t('notebooks.confirm')}
                      </button>
                      <button
                        className="btn btn--text"
                        type="button"
                        onClick={() => setConfirmDelete(null)}
                      >
                        {t('notebooks.cancel')}
                      </button>
                    </div>
                  )}
                </li>
              );
            })}
          </ul>
        )}

        {totalPages > 1 && (
          <nav className="flex items-center justify-center gap-3 pt-1">
            <button
              className="btn btn--tonal"
              type="button"
              disabled={page <= 1 || trashQuery.isFetching}
              onClick={() => setPage(page - 1)}
            >
              {t('notebooks.prev')}
            </button>
            <span className="text-xs text-muted">
              {t('notebooks.pageOf', { page, total: totalPages })}
            </span>
            <button
              className="btn btn--tonal"
              type="button"
              disabled={page >= totalPages || trashQuery.isFetching}
              onClick={() => setPage(page + 1)}
            >
              {t('notebooks.next')}
            </button>
          </nav>
        )}
      </div>
    </Modal>
  );
}
