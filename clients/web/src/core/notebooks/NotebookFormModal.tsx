import { type ChangeEvent, type FormEvent } from 'react';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import type { NotebookVisibility } from '@core/notebooks/notebook-api';
import { Modal } from '@core/ui/Modal';

export const MAX_TITLE = 120;
export const MAX_DESCRIPTION = 2000;
export const MAX_SLUG = 60;
export const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const VISIBILITIES: readonly NotebookVisibility[] = ['private', 'public'];

export interface NotebookFormModalProps {
  mode: 'create' | 'edit';
  title: string;
  description: string;
  slug: string;
  visibility: NotebookVisibility;
  submitted: boolean;
  pending: boolean;
  error: unknown;
  onTitleChange: (event: ChangeEvent<HTMLInputElement>) => void;
  onDescriptionChange: (value: string) => void;
  onSlugChange: (event: ChangeEvent<HTMLInputElement>) => void;
  onVisibilityChange: (visibility: NotebookVisibility) => void;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void;
  onClose: () => void;
}

export function NotebookFormModal({
  mode,
  title,
  description,
  slug,
  visibility,
  submitted,
  pending,
  error,
  onTitleChange,
  onDescriptionChange,
  onSlugChange,
  onVisibilityChange,
  onSubmit,
  onClose,
}: NotebookFormModalProps) {
  const t = useTranslator();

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

  const trimmedSlug = slug.trim();
  const slugError =
    !submitted && !trimmedSlug
      ? null
      : trimmedSlug.length <= MAX_SLUG && SLUG_PATTERN.test(trimmedSlug)
        ? null
        : t('notebooks.slugInvalid', { max: MAX_SLUG });

  const formFailure = error ? describeProblem(error, t) : null;

  return (
    <Modal
      title={t(mode === 'create' ? 'notebooks.formCreate' : 'notebooks.formEdit')}
      onClose={onClose}
    >
      <form className="flex flex-col gap-3" onSubmit={onSubmit} noValidate>
        <div className="flex flex-col gap-1.5">
          <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
            <label htmlFor="nb-title" className="shrink-0 text-xs font-medium text-muted">
              {t('notebooks.fieldTitle')}
            </label>
            {titleError && (
              <p id="nb-title-error" className="text-right text-xs text-error">
                {titleError}
              </p>
            )}
          </div>
          <input
            id="nb-title"
            className="text-input"
            data-autofocus
            value={title}
            onChange={onTitleChange}
            aria-invalid={titleError !== null}
            aria-describedby={titleError ? 'nb-title-error' : undefined}
          />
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
            onChange={(event) => onDescriptionChange(event.target.value)}
            aria-invalid={descriptionError !== null}
            aria-describedby={descriptionError ? 'nb-description-error' : undefined}
          />
        </div>

        {mode === 'create' && (
          <div className="grid gap-3 sm:grid-cols-2">
            <div className="flex flex-col gap-1.5">
              <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                <label htmlFor="nb-slug" className="shrink-0 text-xs font-medium text-muted">
                  {t('notebooks.fieldSlug')}
                </label>
                {slugError && (
                  <p id="nb-slug-error" className="text-right text-xs text-error">
                    {slugError}
                  </p>
                )}
              </div>
              <input
                id="nb-slug"
                className="text-input font-mono"
                autoComplete="off"
                value={slug}
                onChange={onSlugChange}
                aria-invalid={slugError !== null}
                aria-describedby={slugError ? 'nb-slug-error' : undefined}
              />
            </div>

            <div className="flex flex-col gap-1.5">
              <span className="text-xs font-medium text-muted">
                {t('notebooks.fieldVisibility')}
              </span>
              <div className="flex h-11 items-center gap-1 rounded-xl bg-ink/4 p-1" role="radiogroup">
                {VISIBILITIES.map((option) => (
                  <button
                    key={option}
                    className={`btn h-9 flex-1 ${
                      visibility === option ? 'btn--filled' : 'btn--text'
                    }`}
                    type="button"
                    role="radio"
                    aria-checked={visibility === option}
                    onClick={() => onVisibilityChange(option)}
                  >
                    {t(option === 'public' ? 'notebooks.public' : 'notebooks.private')}
                  </button>
                ))}
              </div>
            </div>
          </div>
        )}

        {formFailure && (
          <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
            {formFailure.message}
            {formFailure.trace && (
              <span className="mt-0.5 block font-mono text-[0.6875rem] opacity-70">
                {t('problem.trace', { trace: formFailure.trace })}
              </span>
            )}
          </p>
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
