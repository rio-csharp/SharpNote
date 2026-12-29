import { useMemo, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import type { MovePageRequest, PageTreeNode } from '@core/pages/page-api';
import { Modal } from '@core/ui/Modal';
import {
  computeMoveToParentPayload,
  getMoveDestinations,
  getSubtreeHeight,
} from './page-tree-utils';

export interface PageMoveDialogProps {
  page: PageTreeNode;
  tree: readonly PageTreeNode[];
  pending: boolean;
  onMove: (pageId: string, payload: MovePageRequest) => void;
  onClose: () => void;
}

export function PageMoveDialog({ page, tree, pending, onMove, onClose }: PageMoveDialogProps) {
  const t = useTranslator();
  const [filter, setFilter] = useState('');

  const sourceHeight = useMemo(() => getSubtreeHeight(page), [page]);

  const destinationPlan = useMemo(
    () => getMoveDestinations(tree, page.id, sourceHeight),
    [tree, page.id, sourceHeight],
  );

  const destinations = useMemo(() => {
    const query = filter.trim().toLowerCase();
    if (!query) {
      return destinationPlan.destinations;
    }
    return destinationPlan.destinations.filter(
      (destination) =>
        destination.title.toLowerCase().includes(query) ||
        destination.slug.toLowerCase().includes(query),
    );
  }, [destinationPlan, filter]);

  const canMoveToRoot = destinationPlan.canAppendToRoot;

  function chooseParent(parentId: string | null): void {
    if (pending) {
      return;
    }
    const payload = computeMoveToParentPayload(tree, page.id, parentId);
    if (payload) {
      onMove(page.id, payload);
    } else {
      onClose();
    }
  }

  return (
    <Modal title={t('pages.moveTitle')} subtitle={page.title} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <input
          type="search"
          data-autofocus
          value={filter}
          onChange={(event) => setFilter(event.target.value)}
          placeholder={t('pages.moveSearchPlaceholder')}
          aria-label={t('pages.moveSearchPlaceholder')}
          className="text-input"
        />

        <div className="flex max-h-72 flex-col gap-1 overflow-y-auto rounded-xl border border-line-strong/30 bg-ink/2 p-1.5">
          {!filter.trim() && (
            <button
              type="button"
              disabled={pending || !canMoveToRoot}
              onClick={() => chooseParent(null)}
              className="flex w-full cursor-pointer items-center gap-2 rounded-lg px-2.5 py-2 text-left text-sm text-ink transition-colors hover:bg-ink/6 disabled:cursor-not-allowed disabled:opacity-45"
            >
              <span className="font-medium">{t('pages.moveRoot')}</span>
            </button>
          )}

          {destinations.length === 0 ? (
            <p className="px-2.5 py-4 text-center text-xs text-muted">{t('pages.moveEmpty')}</p>
          ) : (
            destinations.map((dest) => (
              <button
                key={dest.id}
                type="button"
                disabled={pending || dest.disabled}
                style={{ paddingLeft: `${dest.depth * 14 + 10}px` }}
                onClick={() => chooseParent(dest.id)}
                className="flex w-full cursor-pointer items-center gap-1.5 rounded-lg py-1.5 pr-2.5 text-left text-sm text-ink transition-colors hover:bg-ink/6 disabled:cursor-not-allowed disabled:opacity-45"
              >
                <span className="flex h-5 w-5 shrink-0 items-center justify-center" aria-hidden="true">
                  {dest.icon ? (
                    <span className="text-sm leading-none">{dest.icon}</span>
                  ) : (
                    <svg
                      className="h-4 w-4 text-muted"
                      viewBox="0 0 24 24"
                      fill="none"
                      stroke="currentColor"
                      strokeWidth={1.8}
                      strokeLinecap="round"
                      strokeLinejoin="round"
                    >
                      <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8l-5-5Z" />
                      <path d="M14 3v5h5" />
                    </svg>
                  )}
                </span>
                <span className="min-w-0 flex-1 truncate">{dest.title}</span>
              </button>
            ))
          )}
        </div>

        <div className="flex justify-end">
          <button type="button" className="btn btn--text" disabled={pending} onClick={onClose}>
            {t('notebooks.cancel')}
          </button>
        </div>
      </div>
    </Modal>
  );
}
