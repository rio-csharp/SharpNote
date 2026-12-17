import { useId, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import type { NotebookVisibility } from '@core/notebooks/notebook-api';
import { Modal } from '@core/ui/Modal';
import { handleRovingKeyDown } from '@core/ui/roving-focus';

export const MAX_TITLE = 120;
export const MAX_DESCRIPTION = 2000;
export const MAX_SLUG = 60;
export const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const VISIBILITIES: readonly NotebookVisibility[] = ['private', 'public'];

function slugify(value: string): string {
  return value
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, MAX_SLUG)
    .replace(/-+$/g, '');
}

export interface NotebookFormValues {
  title: string;
  description: string | null;
  slug: string;
  visibility: NotebookVisibility;
}

export interface NotebookFormModalProps {
  mode: 'create' | 'edit';
  initialTitle?: string;
  initialDescription?: string;
  pending: boolean;
  error: unknown;
  onSubmit: (values: NotebookFormValues) => void;
  onClose: () => void;
}

export function NotebookFormModal({
  mode,
  initialTitle = '',
  initialDescription = '',
  pending,
  error,
  onSubmit,
  onClose,
}: NotebookFormModalProps) {
  const t = useTranslator();
  const visibilityLabelId = useId();
  const visibilityRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const [title, setTitle] = useState(initialTitle);
  const [description, setDescription] = useState(initialDescription);
  const [slug, setSlug] = useState('');
  const [visibility, setVisibility] = useState<NotebookVisibility>('private');
  const [submitted, setSubmitted] = useState(false);
  const slugTouchedRef = useRef(false);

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

  function handleTitleChange(event: ChangeEvent<HTMLInputElement>): void {
    const value = event.target.value;
    setTitle(value);
    if (mode === 'create' && !slugTouchedRef.current) {
      setSlug(slugify(value));
    }
  }

  function handleSlugChange(event: ChangeEvent<HTMLInputElement>): void {
    slugTouchedRef.current = true;
    setSlug(event.target.value);
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setSubmitted(true);

    const creating = mode === 'create';
    const titleInvalid = !trimmedTitle || trimmedTitle.length > MAX_TITLE;
    const descriptionInvalid = description.trim().length > MAX_DESCRIPTION;
    const slugInvalid =
      creating && (trimmedSlug.length > MAX_SLUG || !SLUG_PATTERN.test(trimmedSlug));

    if (titleInvalid || descriptionInvalid || slugInvalid || pending) {
      return;
    }

    onSubmit({
      title: trimmedTitle,
      description: description.trim() || null,
      slug: trimmedSlug,
      visibility,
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
            onChange={handleTitleChange}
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
            onChange={(event) => setDescription(event.target.value)}
            aria-invalid={descriptionError !== null}
            aria-describedby={descriptionError ? 'nb-description-error' : undefined}
          />
        </div>

        {mode === 'create' && (
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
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
                onChange={handleSlugChange}
                aria-invalid={slugError !== null}
                aria-describedby={slugError ? 'nb-slug-error' : undefined}
              />
            </div>

            <div className="flex flex-col gap-1.5">
              <span id={visibilityLabelId} className="text-xs font-medium text-muted">
                {t('notebooks.fieldVisibility')}
              </span>
              <div
                className="flex h-11 items-center gap-1 rounded-xl bg-ink/4 p-1"
                role="radiogroup"
                aria-labelledby={visibilityLabelId}
              >
                {VISIBILITIES.map((option, index) => {
                  const selected = visibility === option;
                  return (
                    <button
                      key={option}
                      ref={(el) => {
                        visibilityRefs.current[index] = el;
                      }}
                      className={`btn h-9 flex-1 ${selected ? 'btn--filled' : 'btn--text'}`}
                      type="button"
                      role="radio"
                      aria-checked={selected}
                      tabIndex={selected ? 0 : -1}
                      onClick={() => setVisibility(option)}
                      onKeyDown={(event) =>
                        handleRovingKeyDown(event, VISIBILITIES.length, index, (next) => {
                          const value = VISIBILITIES[next];
                          if (value) {
                            setVisibility(value);
                            visibilityRefs.current[next]?.focus();
                          }
                        })
                      }
                    >
                      {t(option === 'public' ? 'notebooks.public' : 'notebooks.private')}
                    </button>
                  );
                })}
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
