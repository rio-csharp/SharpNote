import { useRef, useState, type FormEvent } from 'react';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import type { PageKind } from '@core/pages/page-api';
import { Modal } from '@core/ui/Modal';
import { handleRovingKeyDown } from '@core/ui/roving-focus';

export const MAX_PAGE_TITLE = 200;
export const MAX_PAGE_SLUG = 80;
export const PAGE_SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

export type PageModalState =
  | { mode: 'create'; parentId: string | null; parentTitle: string | null; initialKind: PageKind }
  | { mode: 'edit'; pageId: string; title: string; isArchived: boolean }
  | { mode: 'slug'; pageId: string; title: string; slug: string };

export interface PageFormModalProps {
  state: PageModalState;
  pending: boolean;
  error: unknown;
  onCreate: (payload: {
    title: string;
    kind: PageKind;
    parentId: string | null;
    slug: string | null;
  }) => void;
  onEdit: (payload: { pageId: string; title: string; isArchived: boolean }) => void;
  onChangeSlug: (payload: { pageId: string; slug: string }) => void;
  onClose: () => void;
}

export function PageFormModal({
  state,
  pending,
  error,
  onCreate,
  onEdit,
  onChangeSlug,
  onClose,
}: PageFormModalProps) {
  const t = useTranslator();

  const [title, setTitle] = useState(state.mode === 'edit' ? state.title : '');
  const kindRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const [kind, setKind] = useState<PageKind>(state.mode === 'create' ? state.initialKind : 'document');
  const [slug, setSlug] = useState(state.mode === 'slug' ? state.slug : '');
  const [isArchived, setIsArchived] = useState(state.mode === 'edit' ? state.isArchived : false);
  const [submitted, setSubmitted] = useState(false);

  const trimmedTitle = title.trim();
  const trimmedSlug = slug.trim();

  const titleRequired = submitted && state.mode !== 'slug' && !trimmedTitle;
  const titleTooLong = submitted && state.mode !== 'slug' && trimmedTitle.length > MAX_PAGE_TITLE;
  const titleInvalid = titleRequired || titleTooLong;

  const slugInvalid =
    submitted &&
    ((state.mode === 'create' &&
      trimmedSlug.length > 0 &&
      (trimmedSlug.length > MAX_PAGE_SLUG || !PAGE_SLUG_PATTERN.test(trimmedSlug))) ||
      (state.mode === 'slug' &&
        (trimmedSlug.length > MAX_PAGE_SLUG || !PAGE_SLUG_PATTERN.test(trimmedSlug))));

  const failure = error ? describeProblem(error, t) : null;

  const modalTitle =
    state.mode === 'create'
      ? t('pages.formCreate')
      : state.mode === 'edit'
        ? t('pages.formEdit')
        : t('pages.formSlug');

  const modalSubtitle =
    state.mode === 'create'
      ? state.parentTitle
        ? t('pages.parentLabel', { title: state.parentTitle })
        : t('pages.rootParent')
      : state.title;

  function handleSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setSubmitted(true);

    if (pending) {
      return;
    }

    if (state.mode === 'create') {
      if (!trimmedTitle || trimmedTitle.length > MAX_PAGE_TITLE) {
        return;
      }
      if (
        trimmedSlug.length > 0 &&
        (trimmedSlug.length > MAX_PAGE_SLUG || !PAGE_SLUG_PATTERN.test(trimmedSlug))
      ) {
        return;
      }
      onCreate({
        title: trimmedTitle,
        kind,
        parentId: state.parentId,
        slug: trimmedSlug || null,
      });
      return;
    }

    if (state.mode === 'edit') {
      if (!trimmedTitle || trimmedTitle.length > MAX_PAGE_TITLE) {
        return;
      }
      onEdit({ pageId: state.pageId, title: trimmedTitle, isArchived });
      return;
    }

    if (trimmedSlug.length > MAX_PAGE_SLUG || !PAGE_SLUG_PATTERN.test(trimmedSlug)) {
      return;
    }
    onChangeSlug({ pageId: state.pageId, slug: trimmedSlug });
  }

  return (
    <Modal title={modalTitle} subtitle={modalSubtitle} onClose={onClose}>
      <form className="flex flex-col gap-3" onSubmit={handleSubmit} noValidate>
        {state.mode === 'create' && (
          <div className="flex flex-col gap-1.5">
            <span className="text-xs font-medium text-muted">{t('pages.fieldKind')}</span>
            <div className="grid grid-cols-2 gap-2" role="radiogroup" aria-label={t('pages.fieldKind')}>
              {(['document', 'folder'] as const).map((option, index, list) => {
                const selected = kind === option;
                return (
                  <button
                    key={option}
                    ref={(el) => {
                      kindRefs.current[index] = el;
                    }}
                    type="button"
                    role="radio"
                    aria-checked={selected}
                    tabIndex={selected ? 0 : -1}
                    onClick={() => setKind(option)}
                    onKeyDown={(event) =>
                      handleRovingKeyDown(event, list.length, index, (next) => {
                        const value = list[next];
                        if (value) {
                          setKind(value);
                          kindRefs.current[next]?.focus();
                        }
                      })
                    }
                    className={`flex cursor-pointer items-center justify-center gap-2 rounded-xl border px-3 py-2 text-sm font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary ${
                      selected
                        ? 'border-primary bg-primary/12 text-primary'
                        : 'border-line-strong/40 bg-ink/3 text-muted hover:text-ink'
                    }`}
                  >
                    {option === 'document' ? t('pages.kindDocument') : t('pages.kindFolder')}
                  </button>
                );
              })}
            </div>
          </div>
        )}

        {state.mode !== 'slug' && (
          <div className="flex flex-col gap-1.5">
            <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
              <label htmlFor="page-title" className="shrink-0 text-xs font-medium text-muted">
                {t('pages.fieldTitle')}
              </label>
              {titleInvalid && (
                <p id="page-title-error" className="text-right text-xs text-error">
                  {titleRequired
                    ? t('pages.titleRequired')
                    : t('pages.titleTooLong', { max: MAX_PAGE_TITLE })}
                </p>
              )}
            </div>
            <input
              id="page-title"
              className="text-input"
              autoComplete="off"
              data-autofocus
              value={title}
              onChange={(event) => setTitle(event.target.value)}
              aria-invalid={titleInvalid}
              aria-describedby={titleInvalid ? 'page-title-error' : undefined}
            />
          </div>
        )}

        {state.mode === 'edit' && (
          <label className="flex cursor-pointer items-center gap-2.5 rounded-xl bg-ink/4 px-3 py-2.5 text-sm text-ink">
            <input
              type="checkbox"
              className="h-4 w-4 accent-primary"
              checked={isArchived}
              onChange={(event) => setIsArchived(event.target.checked)}
            />
            <span>{t('pages.fieldArchived')}</span>
          </label>
        )}

        {(state.mode === 'create' || state.mode === 'slug') && (
          <div className="flex flex-col gap-1.5">
            <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
              <label htmlFor="page-slug" className="shrink-0 text-xs font-medium text-muted">
                {state.mode === 'create' ? t('pages.fieldSlugOptional') : t('pages.fieldSlug')}
              </label>
              {slugInvalid && (
                <p id="page-slug-error" className="text-right text-xs text-error">
                  {t('pages.slugInvalid', { max: MAX_PAGE_SLUG })}
                </p>
              )}
            </div>
            <input
              id="page-slug"
              className="text-input font-mono"
              autoComplete="off"
              data-autofocus={state.mode === 'slug' ? '' : undefined}
              value={slug}
              onChange={(event) => setSlug(event.target.value)}
              aria-invalid={slugInvalid}
              aria-describedby={slugInvalid ? 'page-slug-error' : undefined}
            />
            {state.mode === 'slug' && (
              <p className="text-xs text-muted">{t('pages.slugWarning')}</p>
            )}
          </div>
        )}

        {failure && (
          <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
            {failure.message}
          </p>
        )}

        <div className="mt-1 flex justify-end gap-2">
          <button className="btn btn--text" type="button" onClick={onClose} disabled={pending}>
            {t('notebooks.cancel')}
          </button>
          <button className="btn btn--filled min-w-24" type="submit" disabled={pending}>
            {pending
              ? state.mode === 'create'
                ? t('notebooks.creating')
                : t('notebooks.saving')
              : state.mode === 'create'
                ? t('notebooks.create')
                : t('notebooks.save')}
          </button>
        </div>
      </form>
    </Modal>
  );
}
