import type { ChangeEvent, FormEvent, RefObject } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { CloseIcon, SearchIcon } from '@core/ui/icons';

export interface HomeSearchBarProps {
  signedIn: boolean;
  queryInput: string;
  inputRef: RefObject<HTMLInputElement | null>;
  onChange: (event: ChangeEvent<HTMLInputElement>) => void;
  onClear: () => void;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void;
}

export function HomeSearchBar({
  signedIn,
  queryInput,
  inputRef,
  onChange,
  onClear,
  onSubmit,
}: HomeSearchBarProps) {
  const t = useTranslator();

  return (
    <search>
      <form className={`w-full ${signedIn ? '' : 'mt-6'}`} onSubmit={onSubmit}>
        <label className="flex items-center gap-3 rounded-full border border-line-strong bg-card/75 px-5 py-3 text-left shadow-xs backdrop-blur-md transition-[border-color,box-shadow,background-color] hover:border-primary/60 focus-within:border-primary focus-within:bg-card focus-within:ring-3 focus-within:ring-primary/20 sm:py-3.5">
          <SearchIcon className="h-5 w-5 shrink-0 text-muted" />

          <input
            ref={inputRef}
            type="search"
            className="min-w-0 flex-1 appearance-none bg-transparent text-base text-ink outline-none placeholder:text-muted [&::-webkit-search-cancel-button]:appearance-none [&::-webkit-search-decoration]:appearance-none"
            value={queryInput}
            onChange={onChange}
            placeholder={t('home.searchPlaceholder')}
            aria-label={t('home.searchPlaceholder')}
          />

          {queryInput ? (
            <button
              className="shrink-0 cursor-pointer rounded-full p-1 text-muted transition-colors hover:bg-ink/5 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
              type="button"
              onClick={onClear}
              aria-label={t('home.searchClear')}
            >
              <CloseIcon className="h-4 w-4" />
            </button>
          ) : (
            <kbd
              aria-hidden="true"
              className="hidden rounded-md border border-line-strong/40 bg-ink/5 px-1.5 py-0.5 font-mono text-[0.6875rem] leading-none text-muted sm:inline"
            >
              /
            </kbd>
          )}
        </label>
      </form>
    </search>
  );
}
