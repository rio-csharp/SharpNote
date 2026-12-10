import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { describeProblem } from '@core/http/api-problem';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { pageApi } from '@core/pages/page-api';
import { Modal } from '@core/ui/Modal';

const TRASH_PAGE_SIZE = 10;

export interface PageTrashModalProps {
  notebookId: string;
  notebookTitle: string;
  onClose: () => void;
  onChanged: () => void;
}

export function PageTrashModal({
  notebookId,
  notebookTitle,
  onClose,
  onChanged,
}: PageTrashModalProps) {
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const queryClient = useQueryClient();

  const [page, setPage] = useState(1);
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);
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
      setConfirmDeleteId(null);
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'trash'] });
      onChanged();
    },
    onError: (error) => setActionError(error),
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => pageApi.delete(id),
    onMutate: () => {
      setActionError(null);
      setConfirmDeleteId(null);
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'trash'] });
      onChanged();
    },
    onError: (error) => setActionError(error),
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
            {items.map((item) => (
              <li
                key={item.id}
                className="flex flex-col gap-2 rounded-xl bg-ink/4 px-3 py-2.5"
              >
                <div className="flex items-center gap-2">
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-medium text-ink">{item.title}</p>
                    <p className="truncate text-xs text-muted">
                      {item.kind === 'folder' ? t('pages.kindFolder') : t('pages.kindDocument')} ·{' '}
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
                    onClick={() => setConfirmDeleteId(item.id)}
                  >
                    {t('pages.delete')}
                  </button>
                </div>

                {confirmDeleteId === item.id && (
                  <div className="flex flex-wrap items-center gap-1.5 border-t border-line-strong/30 pt-2">
                    <span className="flex-1 text-xs text-error" role="alert">
                      {t('pages.confirmDelete')}
                    </span>
                    <button
                      className="btn btn--filled"
                      type="button"
                      disabled={busy}
                      onClick={() => deleteMutation.mutate(item.id)}
                    >
                      {t('notebooks.confirm')}
                    </button>
                    <button
                      className="btn btn--text"
                      type="button"
                      onClick={() => setConfirmDeleteId(null)}
                    >
                      {t('notebooks.cancel')}
                    </button>
                  </div>
                )}
              </li>
            ))}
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
