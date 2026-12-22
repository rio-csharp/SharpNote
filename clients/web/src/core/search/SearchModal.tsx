import { useQuery } from '@tanstack/react-query';
import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { handleRovingKeyDown } from '@core/ui/roving-focus';
import { searchApi, type SearchNoteHit } from './search-api';
import { HighlightedText, SearchHitIcon } from './SearchHitParts';

type SearchScope = 'current' | 'all';

const SEARCH_DEBOUNCE_MS = 200;

export interface SearchModalProps {
  currentNotebook?: { id: string; title: string } | null;
  accessCode?: string | null;
  codeEpoch?: number;
  canSearchAll: boolean;
  onSelectHit: (hit: SearchNoteHit) => void;
  onClose: () => void;
}

export function SearchModal({
  currentNotebook = null,
  accessCode = null,
  codeEpoch = 0,
  canSearchAll,
  onSelectHit,
  onClose,
}: SearchModalProps) {
  const t = useTranslator();
  const listboxId = useId();
  const dialogRef = useRef<HTMLDialogElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const scopeRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const onCloseRef = useRef(onClose);
  const ignoreCloseRef = useRef(false);

  const [scope, setScope] = useState<SearchScope>(currentNotebook ? 'current' : 'all');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [input, setInput] = useState('');
  const [debouncedQuery, setDebouncedQuery] = useState('');
  const [selectedIndex, setSelectedIndex] = useState(0);

  useEffect(() => {
    onCloseRef.current = onClose;
  });

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) {
      return;
    }

    const previousFocus =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;

    ignoreCloseRef.current = false;
    if (!dialog.open) {
      dialog.showModal();
    }
    inputRef.current?.focus();

    const restoreFocus = () => {
      if (previousFocus?.isConnected) {
        previousFocus.focus();
      }
    };

    if ('closedBy' in HTMLDialogElement.prototype) {
      return () => {
        if (dialog.open) {
          ignoreCloseRef.current = true;
          dialog.close();
        }
        restoreFocus();
      };
    }

    const isOutside = (event: PointerEvent) => {
      const rect = dialog.getBoundingClientRect();
      return (
        event.clientX < rect.left ||
        event.clientX > rect.right ||
        event.clientY < rect.top ||
        event.clientY > rect.bottom
      );
    };

    let pressedOutside = false;
    const onPointerDown = (event: PointerEvent) => {
      pressedOutside = isOutside(event);
    };
    const onPointerUp = (event: PointerEvent) => {
      if (pressedOutside && isOutside(event)) {
        dialog.close();
      }
      pressedOutside = false;
    };

    dialog.addEventListener('pointerdown', onPointerDown);
    dialog.addEventListener('pointerup', onPointerUp);

    return () => {
      dialog.removeEventListener('pointerdown', onPointerDown);
      dialog.removeEventListener('pointerup', onPointerUp);
      if (dialog.open) {
        ignoreCloseRef.current = true;
        dialog.close();
      }
      restoreFocus();
    };
  }, []);

  const effectiveScope: SearchScope =
    scope === 'current' && currentNotebook
      ? 'current'
      : canSearchAll
        ? 'all'
        : currentNotebook
          ? 'current'
          : 'all';

  useEffect(() => {
    const trimmed = input.trim();
    if (!trimmed) {
      const immediate = window.setTimeout(() => setDebouncedQuery(''), 0);
      return () => window.clearTimeout(immediate);
    }
    const timer = window.setTimeout(() => {
      setDebouncedQuery(trimmed);
      setSelectedIndex(0);
    }, SEARCH_DEBOUNCE_MS);
    return () => window.clearTimeout(timer);
  }, [input]);

  const targetNotebookId = effectiveScope === 'current' ? (currentNotebook?.id ?? null) : null;
  const targetAccessCode = effectiveScope === 'current' ? accessCode : null;

  const searchQuery = useQuery({
    queryKey: [
      'notes-search',
      targetNotebookId,
      effectiveScope === 'current' ? codeEpoch : 0,
      includeArchived,
      debouncedQuery,
    ],
    queryFn: ({ signal }) =>
      searchApi.search({
        query: debouncedQuery,
        notebookId: targetNotebookId,
        code: targetAccessCode,
        includeArchived,
        signal,
      }),
    enabled: debouncedQuery.length > 0 && (targetNotebookId !== null || canSearchAll),
    staleTime: 15_000,
  });

  const items = searchQuery.data?.items ?? [];
  const isStale = input.trim() !== debouncedQuery;
  const activeIndex = items.length > 0 ? Math.min(selectedIndex, items.length - 1) : 0;
  const failure = searchQuery.isError ? describeProblem(searchQuery.error, t) : null;

  useEffect(() => {
    if (items.length === 0) {
      return;
    }
    const activeEl = document.getElementById(`${listboxId}-opt-${activeIndex}`);
    activeEl?.scrollIntoView?.({ block: 'nearest' });
  }, [activeIndex, items.length, listboxId]);

  function handleKeyDown(event: KeyboardEvent<HTMLInputElement>): void {
    if (event.nativeEvent.isComposing || event.keyCode === 229 || isStale) {
      return;
    }

    if (event.key === 'ArrowDown') {
      if (items.length > 0) {
        event.preventDefault();
        setSelectedIndex((current) => (current + 1) % items.length);
      }
      return;
    }

    if (event.key === 'ArrowUp') {
      if (items.length > 0) {
        event.preventDefault();
        setSelectedIndex((current) => (current - 1 + items.length) % items.length);
      }
      return;
    }

    if (event.key === 'Enter') {
      const hit = items[activeIndex];
      if (hit) {
        event.preventDefault();
        onSelectHit(hit);
      }
    }
  }

  return (
    <dialog
      ref={dialogRef}
      aria-label={t('search.title')}
      onCancel={(event) => {
        event.preventDefault();
        onCloseRef.current();
      }}
      onClose={(event) => {
        if (ignoreCloseRef.current || event.currentTarget.open) {
          return;
        }
        onCloseRef.current();
      }}
      className="mx-auto mt-[min(12vh,6rem)] mb-auto w-[calc(100%-2rem)] max-w-2xl overflow-visible bg-transparent p-0"
      {...({ closedby: 'any' } as Record<string, string>)}
    >
      <div className="rounded-2xl bg-linear-to-br from-brand-1/40 via-brand-2/25 to-brand-3/40 p-px shadow-[0_28px_70px_-28px_rgba(30,24,72,0.55)]">
        <div className="flex flex-col overflow-hidden rounded-[15px] bg-elevated backdrop-blur-xl">
          <div className="flex items-center gap-3 border-b border-ink/8 px-4 py-3">
            <svg
              className="h-4.5 w-4.5 shrink-0 text-muted"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              strokeWidth={1.9}
              strokeLinecap="round"
              aria-hidden="true"
            >
              <circle cx="11" cy="11" r="7" />
              <path d="m20 20-3.6-3.6" />
            </svg>
            <input
              ref={inputRef}
              type="search"
              role="combobox"
              aria-autocomplete="list"
              aria-expanded={items.length > 0}
              aria-controls={items.length > 0 ? listboxId : undefined}
              aria-activedescendant={
                items.length > 0 ? `${listboxId}-opt-${activeIndex}` : undefined
              }
              className="min-w-0 flex-1 bg-transparent text-[0.9375rem] text-ink placeholder:text-muted/75 focus:outline-none [&::-webkit-search-cancel-button]:hidden"
              value={input}
              placeholder={t('search.placeholder')}
              aria-label={t('search.placeholder')}
              onChange={(event) => setInput(event.target.value)}
              onKeyDown={handleKeyDown}
            />
            {input && (
              <button
                type="button"
                className="btn btn--icon h-7 w-7 shrink-0"
                aria-label={t('home.searchClear')}
                onClick={() => {
                  setInput('');
                  setDebouncedQuery('');
                  inputRef.current?.focus();
                }}
              >
                <svg
                  className="h-3.5 w-3.5"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth={2}
                  strokeLinecap="round"
                  aria-hidden="true"
                >
                  <path d="M18 6 6 18M6 6l12 12" />
                </svg>
              </button>
            )}
            <button
              type="button"
              onClick={onClose}
              className="hidden cursor-pointer rounded-md border border-ink/12 bg-ink/4 px-1.5 py-0.5 font-mono text-[0.6875rem] text-muted transition-colors hover:bg-ink/8 hover:text-ink sm:inline-block"
              aria-label={t('notebooks.close')}
            >
              ESC
            </button>
          </div>

          <div className="flex flex-wrap items-center justify-between gap-2 border-b border-ink/6 bg-ink/2 px-4 py-2">
            {currentNotebook && canSearchAll ? (
              <div
                className="inline-flex items-center gap-0.5 rounded-lg bg-ink/6 p-0.5"
                role="radiogroup"
                aria-label={t('search.title')}
              >
                {(['current', 'all'] as const).map((option, index, list) => {
                  const selected = effectiveScope === option;
                  return (
                    <button
                      key={option}
                      ref={(el) => {
                        scopeRefs.current[index] = el;
                      }}
                      type="button"
                      role="radio"
                      aria-checked={selected}
                      tabIndex={selected ? 0 : -1}
                      className={`cursor-pointer rounded-md px-2.5 py-1 text-xs font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary ${
                        selected ? 'bg-elevated text-ink shadow-xs' : 'text-muted hover:text-ink'
                      }`}
                      onClick={() => {
                        setScope(option);
                        setSelectedIndex(0);
                      }}
                      onKeyDown={(event) =>
                        handleRovingKeyDown(event, list.length, index, (next) => {
                          const nextScope = list[next];
                          if (nextScope) {
                            setScope(nextScope);
                            setSelectedIndex(0);
                            scopeRefs.current[next]?.focus();
                          }
                        })
                      }
                    >
                      {option === 'current' ? t('search.scopeCurrent') : t('search.scopeAll')}
                    </button>
                  );
                })}
              </div>
            ) : (
              <span className="truncate text-xs font-medium text-muted">
                {currentNotebook ? currentNotebook.title : t('search.scopeAll')}
              </span>
            )}

            <button
              type="button"
              role="switch"
              aria-checked={includeArchived}
              onClick={() => setIncludeArchived((current) => !current)}
              className={`inline-flex cursor-pointer items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs font-medium transition-colors ${
                includeArchived
                  ? 'bg-primary/14 text-primary'
                  : 'text-muted hover:bg-ink/5 hover:text-ink'
              }`}
            >
              <span
                className={`h-1.5 w-1.5 rounded-full transition-colors ${
                  includeArchived ? 'bg-primary' : 'bg-muted/50'
                }`}
                aria-hidden="true"
              />
              {t('search.includeArchived')}
            </button>
          </div>

          <div className="max-h-[min(56vh,26rem)] min-h-40 overflow-y-auto p-2">
            {!debouncedQuery ? (
              <div className="flex h-36 flex-col items-center justify-center gap-2 text-center text-muted">
                <svg
                  className="h-6 w-6 opacity-45"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth={1.6}
                  strokeLinecap="round"
                  aria-hidden="true"
                >
                  <circle cx="11" cy="11" r="7" />
                  <path d="m20 20-3.6-3.6" />
                </svg>
                <p className="text-xs">{t('search.hint')}</p>
              </div>
            ) : searchQuery.isFetching && items.length === 0 ? (
              <div className="flex h-36 items-center justify-center">
                <p className="text-xs text-muted" role="status">
                  {t('search.loading')}
                </p>
              </div>
            ) : failure ? (
              <p
                className="m-2 rounded-xl bg-error-soft px-3 py-2 text-xs text-on-error-soft"
                role="alert"
              >
                {failure.message}
              </p>
            ) : items.length === 0 ? (
              <div className="flex h-36 items-center justify-center">
                <p className="text-xs text-muted">{t('search.empty')}</p>
              </div>
            ) : (
              <div
                id={listboxId}
                className={`flex flex-col gap-0.5 transition-opacity ${isStale ? 'pointer-events-none opacity-50' : ''}`}
                role="listbox"
                aria-label={t('search.title')}
              >
                {items.map((hit, index) => {
                  const selected = index === activeIndex;
                  return (
                    <button
                      key={`${hit.pageId}-${hit.blockId ?? 'title'}`}
                      id={`${listboxId}-opt-${index}`}
                      type="button"
                      role="option"
                      aria-selected={selected}
                      tabIndex={-1}
                      className={`flex w-full cursor-pointer items-start gap-3 rounded-xl px-3 py-2.5 text-left transition-colors ${
                        selected ? 'bg-primary/10' : 'hover:bg-ink/4'
                      }`}
                      onMouseEnter={() => setSelectedIndex(index)}
                      onClick={() => onSelectHit(hit)}
                    >
                      <span className="mt-0.5">
                        <SearchHitIcon hit={hit} />
                      </span>
                      <div className="min-w-0 flex-1">
                        <div className="flex items-center gap-2">
                          <span className="truncate text-sm font-medium text-ink">
                            <HighlightedText text={hit.pageTitle} query={debouncedQuery} />
                          </span>
                          {hit.isArchived && (
                            <span className="shrink-0 rounded-full bg-ink/8 px-1.5 py-0.5 text-[0.625rem] font-medium text-muted">
                              {t('pages.archived')}
                            </span>
                          )}
                          {effectiveScope === 'all' && (
                            <span className="ml-auto shrink-0 truncate rounded-md bg-ink/5 px-1.5 py-0.5 text-[0.6875rem] text-muted">
                              {hit.notebookTitle}
                            </span>
                          )}
                        </div>
                        {hit.blockId ? (
                          <p className="mt-0.5 line-clamp-2 text-xs leading-relaxed text-muted">
                            <HighlightedText text={hit.snippet} query={debouncedQuery} />
                          </p>
                        ) : (
                          <p className="mt-0.5 text-[0.6875rem] text-muted/80">
                            {t('search.titleMatch')}
                          </p>
                        )}
                      </div>
                      {selected && (
                        <span
                          className="mt-0.5 hidden shrink-0 self-center rounded border border-ink/12 bg-elevated px-1.5 py-0.5 font-mono text-[0.625rem] text-muted sm:inline-block"
                          aria-hidden="true"
                        >
                          ↵
                        </span>
                      )}
                    </button>
                  );
                })}
              </div>
            )}
          </div>

          <div className="hidden items-center justify-between border-t border-ink/6 bg-ink/2 px-4 py-2 text-[0.6875rem] text-muted sm:flex">
            <span>{debouncedQuery && !searchQuery.isFetching ? `${items.length}` : ''}</span>
            <div className="flex items-center gap-3">
              <span className="inline-flex items-center gap-1">
                <kbd className="rounded border border-ink/12 bg-elevated px-1 font-mono text-[0.625rem]">
                  ↑
                </kbd>
                <kbd className="rounded border border-ink/12 bg-elevated px-1 font-mono text-[0.625rem]">
                  ↓
                </kbd>
              </span>
              <span className="inline-flex items-center gap-1">
                <kbd className="rounded border border-ink/12 bg-elevated px-1 font-mono text-[0.625rem]">
                  ↵
                </kbd>
              </span>
              <span className="inline-flex items-center gap-1">
                <kbd className="rounded border border-ink/12 bg-elevated px-1 font-mono text-[0.625rem]">
                  ESC
                </kbd>
              </span>
            </div>
          </div>
        </div>
      </div>
    </dialog>
  );
}
