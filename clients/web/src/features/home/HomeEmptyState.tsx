import { useTranslator, type MessageKey } from '@core/i18n/translator';
import type { NotebookScope } from '@core/notebooks/notebook-api';
import {
  GlobeIcon,
  NotebookBookIcon,
  SearchIcon,
  TrashIcon,
  UsersIcon,
} from '@core/ui/icons';

const EMPTY_KEYS: Readonly<Record<NotebookScope, MessageKey>> = {
  mine: 'notebooks.emptyMine',
  shared: 'notebooks.emptyShared',
  public: 'notebooks.emptyPublic',
  trash: 'notebooks.emptyTrash',
};

function EmptyStateIcon({ scope, searching }: { scope: NotebookScope; searching: boolean }) {
  if (searching) {
    return <SearchIcon className="h-5 w-5" strokeWidth={1.7} />;
  }
  if (scope === 'public') {
    return <GlobeIcon className="h-5 w-5" />;
  }
  if (scope === 'shared') {
    return <UsersIcon className="h-5 w-5" />;
  }
  if (scope === 'trash') {
    return <TrashIcon className="h-5 w-5" />;
  }
  return <NotebookBookIcon className="h-5 w-5" strokeWidth={1.7} />;
}

export interface HomeEmptyStateProps {
  scope: NotebookScope;
  appliedQuery: string;
  signedIn: boolean;
  onClearSearch: () => void;
  onCreateNotebook: () => void;
}

export function HomeEmptyState({
  scope,
  appliedQuery,
  signedIn,
  onClearSearch,
  onCreateNotebook,
}: HomeEmptyStateProps) {
  const t = useTranslator();
  const emptyKey: MessageKey = appliedQuery ? 'notebooks.emptySearch' : EMPTY_KEYS[scope];

  return (
    <div className="mx-auto my-6 flex max-w-md flex-col items-center gap-3 rounded-2xl border border-dashed border-line-strong/45 bg-card/55 px-6 py-12 text-center backdrop-blur-sm">
      <span className="flex h-11 w-11 items-center justify-center rounded-2xl bg-primary/12 text-primary">
        <EmptyStateIcon scope={scope} searching={Boolean(appliedQuery)} />
      </span>
      <p className="text-sm text-muted">{t(emptyKey)}</p>
      {appliedQuery ? (
        <button className="btn btn--tonal mt-1" type="button" onClick={onClearSearch}>
          {t('home.searchClear')}
        </button>
      ) : (
        scope === 'mine' &&
        signedIn && (
          <button className="btn btn--tonal mt-1" type="button" onClick={onCreateNotebook}>
            {t('notebooks.new')}
          </button>
        )
      )}
    </div>
  );
}
