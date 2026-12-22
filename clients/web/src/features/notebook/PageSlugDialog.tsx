import { useState, type FormEvent } from 'react';
import { describeProblem, readProblemCode } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { Modal } from '@core/ui/Modal';

export const MAX_PAGE_SLUG = 80;
export const PAGE_SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

export interface PageSlugDialogProps {
  pageId: string;
  title: string;
  initialSlug: string;
  pending: boolean;
  error: unknown;
  onSubmit: (payload: { pageId: string; slug: string }) => void;
  onClose: () => void;
}

export function PageSlugDialog({
  pageId,
  title,
  initialSlug,
  pending,
  error,
  onSubmit,
  onClose,
}: PageSlugDialogProps) {
  const t = useTranslator();
  const [slug, setSlug] = useState(initialSlug);
  const [submitted, setSubmitted] = useState(false);

  const trimmedSlug = slug.trim().toLowerCase();
  const localInvalid =
    submitted && (trimmedSlug.length > MAX_PAGE_SLUG || !PAGE_SLUG_PATTERN.test(trimmedSlug));

  const code = readProblemCode(error);
  const serverSlugMessage =
    code === 'page_slug_taken_in_trash'
      ? t('problem.pageSlugTakenInTrash')
      : code === 'page_slug_taken'
        ? t('problem.pageSlugTaken')
        : null;
  const fallbackFailure = error && !serverSlugMessage ? describeProblem(error, t) : null;

  function handleSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setSubmitted(true);
    if (pending || trimmedSlug.length > MAX_PAGE_SLUG || !PAGE_SLUG_PATTERN.test(trimmedSlug)) {
      return;
    }
    onSubmit({ pageId, slug: trimmedSlug });
  }

  return (
    <Modal title={t('pages.formSlug')} subtitle={title} onClose={onClose}>
      <form className="flex flex-col gap-3" onSubmit={handleSubmit} noValidate>
        <div className="flex flex-col gap-1.5">
          <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
            <label htmlFor="page-slug" className="shrink-0 text-xs font-medium text-muted">
              {t('pages.fieldSlug')}
            </label>
            {(localInvalid || serverSlugMessage) && (
              <p id="page-slug-error" className="text-right text-xs text-error" role="alert">
                {localInvalid ? t('pages.slugInvalid', { max: MAX_PAGE_SLUG }) : serverSlugMessage}
              </p>
            )}
          </div>
          <input
            id="page-slug"
            className="text-input font-mono"
            autoComplete="off"
            data-autofocus
            value={slug}
            onChange={(event) => setSlug(event.target.value)}
            aria-invalid={localInvalid || serverSlugMessage !== null}
            aria-describedby={localInvalid || serverSlugMessage ? 'page-slug-error' : undefined}
          />
          <p className="text-xs text-muted">{t('pages.slugWarning')}</p>
        </div>

        {fallbackFailure && (
          <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
            {fallbackFailure.message}
          </p>
        )}

        <div className="mt-1 flex justify-end gap-2">
          <button className="btn btn--text" type="button" onClick={onClose} disabled={pending}>
            {t('notebooks.cancel')}
          </button>
          <button className="btn btn--filled min-w-24" type="submit" disabled={pending}>
            {pending ? t('notebooks.saving') : t('notebooks.save')}
          </button>
        </div>
      </form>
    </Modal>
  );
}
