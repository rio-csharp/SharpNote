import { useState, type FormEvent } from 'react';
import {
  describeProblem,
  readProblemCode,
  readProblemDetail,
} from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { EmojiPicker } from '@core/ui/EmojiPicker';
import { Modal } from '@core/ui/Modal';

export const MAX_TITLE = 120;
export const MAX_DESCRIPTION = 2000;
export const MAX_SLUG = 60;
export const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

export interface NotebookFormValues {
  title: string;
  description: string | null;
  icon: string | null;
  slug: string | null;
}

export interface NotebookFormModalProps {
  mode: 'create' | 'edit';
  initialTitle?: string;
  initialDescription?: string;
  initialIcon?: string;
  pending: boolean;
  error: unknown;
  onSubmit: (values: NotebookFormValues) => void;
  onReload?: () => void;
  onClose: () => void;
}

export function NotebookFormModal({
  mode,
  initialTitle = '',
  initialDescription = '',
  initialIcon = '',
  pending,
  error,
  onSubmit,
  onReload,
  onClose,
}: NotebookFormModalProps) {
  const t = useTranslator();
  const [title, setTitle] = useState(initialTitle);
  const [description, setDescription] = useState(initialDescription);
  const [icon, setIcon] = useState(initialIcon);
  const [emojiPickerOpen, setEmojiPickerOpen] = useState(false);
  const [slug, setSlug] = useState('');
  const [submitted, setSubmitted] = useState(false);

  const trimmedTitle = title.trim();
  const titleError =
    !submitted && !trimmedTitle
      ? null
      : !trimmedTitle
        ? t('notebooks.titleRequired')
        : trimmedTitle.length > MAX_TITLE
          ? t('notebooks.titleTooLong', { max: MAX_TITLE })
          : null;

  const descriptionError =
    description.trim().length > MAX_DESCRIPTION
      ? t('notebooks.descriptionTooLong', { max: MAX_DESCRIPTION })
      : null;

  const trimmedSlug = slug.trim().toLowerCase();
  const slugError =
    mode === 'create' &&
    trimmedSlug.length > 0 &&
    (trimmedSlug.length > MAX_SLUG || !SLUG_PATTERN.test(trimmedSlug))
      ? t('notebooks.slugInvalid', { max: MAX_SLUG })
      : null;

  const problemCode = readProblemCode(error);
  const problemDetail = readProblemDetail(error);
  const mentionsTrash = Boolean(problemDetail?.toLowerCase().includes('trash'));

  const serverTitleError =
    problemCode === 'notebook_title_taken'
      ? t(mentionsTrash ? 'problem.titleTakenInTrash' : 'problem.titleTaken')
      : null;
  const serverSlugError =
    problemCode === 'notebook_slug_taken'
      ? t(mentionsTrash ? 'problem.slugTakenInTrash' : 'problem.slugTaken')
      : null;
  const serverIconError =
    problemCode === 'notebook_icon_invalid' ? t('problem.invalidIcon') : null;
  const isConcurrencyConflict = problemCode === 'concurrency_conflict';
  const formFailure =
    error && !serverTitleError && !serverSlugError && !serverIconError
      ? describeProblem(error, t)
      : null;

  const visibleTitleError = titleError ?? serverTitleError;
  const visibleSlugError = slugError ?? serverSlugError;

  function handleSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setSubmitted(true);

    const titleInvalid = !trimmedTitle || trimmedTitle.length > MAX_TITLE;
    const descriptionInvalid = description.trim().length > MAX_DESCRIPTION;
    const slugInvalid =
      mode === 'create' &&
      trimmedSlug.length > 0 &&
      (trimmedSlug.length > MAX_SLUG || !SLUG_PATTERN.test(trimmedSlug));

    if (titleInvalid || descriptionInvalid || slugInvalid || pending) {
      return;
    }

    onSubmit({
      title: trimmedTitle,
      description: description.trim() || null,
      icon: icon.trim() || null,
      slug: mode === 'create' && trimmedSlug ? trimmedSlug : null,
    });
  }

  return (
    <Modal
      title={t(mode === 'create' ? 'notebooks.formCreate' : 'notebooks.formEdit')}
      onClose={onClose}
    >
      <form className="flex flex-col gap-3" onSubmit={handleSubmit} noValidate>
        <div className="flex flex-col gap-1.5">
          <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
            <label htmlFor="nb-title" className="shrink-0 text-xs font-medium text-muted">
              {t('notebooks.fieldTitle')}
            </label>
            {visibleTitleError && (
              <p id="nb-title-error" className="text-right text-xs text-error" role="alert">
                {visibleTitleError}
              </p>
            )}
          </div>
          <input
            id="nb-title"
            className="text-input"
            data-autofocus
            value={title}
            onChange={(event) => setTitle(event.target.value)}
            aria-invalid={visibleTitleError !== null}
            aria-describedby={visibleTitleError ? 'nb-title-error' : undefined}
          />
        </div>

        <div className="flex flex-col gap-1.5">
          <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
            <label htmlFor="nb-icon" className="shrink-0 text-xs font-medium text-muted">
              {t('notebooks.fieldIcon')}
            </label>
            {serverIconError && (
              <p id="nb-icon-error" className="text-right text-xs text-error" role="alert">
                {serverIconError}
              </p>
            )}
          </div>
          <div className="flex items-center gap-2">
            <button
              type="button"
              aria-label={t('notebooks.iconPick')}
              title={t('notebooks.iconPick')}
              aria-expanded={emojiPickerOpen}
              onClick={() => setEmojiPickerOpen((prev) => !prev)}
              className={`flex h-11 w-11 shrink-0 cursor-pointer items-center justify-center rounded-xl border text-lg transition-colors ${
                emojiPickerOpen
                  ? 'border-primary bg-primary/10 ring-2 ring-primary/20'
                  : 'border-line-strong/40 bg-ink/4 hover:border-primary/50 hover:bg-ink/8'
              }`}
            >
              {icon.trim() || (
                <svg
                  className="h-5 w-5 text-muted"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth={1.8}
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  aria-hidden="true"
                >
                  <path d="M4 5.5A2.5 2.5 0 0 1 6.5 3H20v16H6.5A2.5 2.5 0 0 0 4 21.5v-16Z" />
                  <path d="M4 21.5A2.5 2.5 0 0 1 6.5 19H20v2H6.5" />
                </svg>
              )}
            </button>
            <input
              id="nb-icon"
              className="text-input flex-1"
              value={icon}
              placeholder="📘"
              onChange={(event) => setIcon(event.target.value)}
              aria-invalid={serverIconError !== null}
              aria-describedby={serverIconError ? 'nb-icon-error' : undefined}
            />
            {icon.trim() && (
              <button
                className="btn btn--text shrink-0 text-xs text-muted"
                type="button"
                onClick={() => setIcon('')}
              >
                {t('notebooks.iconClear')}
              </button>
            )}
          </div>
          {emojiPickerOpen && (
            <EmojiPicker
              selected={icon}
              onSelect={(emoji) => {
                setIcon(emoji);
                setEmojiPickerOpen(false);
              }}
              onClear={() => {
                setIcon('');
                setEmojiPickerOpen(false);
              }}
            />
          )}
        </div>

        <div className="flex flex-col gap-1.5">
          <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
            <label htmlFor="nb-description" className="shrink-0 text-xs font-medium text-muted">
              {t('notebooks.fieldDescription')}
            </label>
            {descriptionError && (
              <p id="nb-description-error" className="text-right text-xs text-error">
                {descriptionError}
              </p>
            )}
          </div>
          <textarea
            id="nb-description"
            rows={3}
            className="text-input h-auto py-2.5"
            value={description}
            onChange={(event) => setDescription(event.target.value)}
            aria-invalid={descriptionError !== null}
            aria-describedby={descriptionError ? 'nb-description-error' : undefined}
          />
        </div>

        {mode === 'create' && (
          <details className="rounded-xl border border-line-strong/30 bg-ink/2 px-3 py-2">
            <summary className="cursor-pointer text-xs font-medium text-muted select-none hover:text-ink">
              {t('notebooks.moreOptions')}
            </summary>
            <div className="mt-2.5 flex flex-col gap-1.5">
              <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                <label htmlFor="nb-slug" className="shrink-0 text-xs font-medium text-muted">
                  {t('notebooks.fieldSlug')}
                </label>
                {visibleSlugError && (
                  <p id="nb-slug-error" className="text-right text-xs text-error" role="alert">
                    {visibleSlugError}
                  </p>
                )}
              </div>
              <input
                id="nb-slug"
                className="text-input font-mono"
                autoComplete="off"
                value={slug}
                onChange={(event) => setSlug(event.target.value)}
                aria-invalid={visibleSlugError !== null}
                aria-describedby={
                  visibleSlugError ? 'nb-slug-error nb-slug-hint' : 'nb-slug-hint'
                }
              />
              <p id="nb-slug-hint" className="text-xs text-muted">
                {t('notebooks.slugAutoHint')}
              </p>
            </div>
          </details>
        )}

        {formFailure && (
          <div className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
            <p>{formFailure.message}</p>
            {isConcurrencyConflict && onReload && (
              <button
                className="btn btn--text mt-1 h-auto px-0 py-0 text-xs font-medium text-on-error-soft underline"
                type="button"
                onClick={onReload}
              >
                {t('notebooks.reload')}
              </button>
            )}
            {formFailure.trace && (
              <span className="mt-0.5 block font-mono text-[0.6875rem] opacity-70">
                {t('problem.trace', { trace: formFailure.trace })}
              </span>
            )}
          </div>
        )}

        <div className="flex justify-end gap-2">
          <button className="btn btn--text" type="button" onClick={onClose}>
            {t('notebooks.cancel')}
          </button>
          <button className="btn btn--filled min-w-24" type="submit" disabled={pending}>
            {mode === 'create'
              ? pending
                ? t('notebooks.creating')
                : t('notebooks.create')
              : pending
                ? t('notebooks.saving')
                : t('notebooks.save')}
          </button>
        </div>
      </form>
    </Modal>
  );
}
