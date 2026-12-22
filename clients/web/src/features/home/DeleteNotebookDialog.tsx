import { useState, type FormEvent } from 'react';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { Modal } from '@core/ui/Modal';

export interface DeleteNotebookDialogProps {
  title: string;
  pending: boolean;
  error: unknown;
  onConfirm: () => void;
  onClose: () => void;
}

export function DeleteNotebookDialog({
  title,
  pending,
  error,
  onConfirm,
  onClose,
}: DeleteNotebookDialogProps) {
  const t = useTranslator();
  const [confirmation, setConfirmation] = useState('');
  const matches = confirmation === title;
  const failure = error ? describeProblem(error, t) : null;

  function handleSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    if (!matches || pending) {
      return;
    }
    onConfirm();
  }

  return (
    <Modal title={t('notebooks.deleteTitle')} subtitle={title} onClose={onClose}>
      <form className="flex flex-col gap-3" onSubmit={handleSubmit} noValidate>
        <p className="text-sm text-ink">{t('notebooks.deleteWarning', { title })}</p>

        <div className="flex flex-col gap-1.5">
          <label htmlFor="delete-notebook-title" className="text-xs font-medium text-muted">
            {t('notebooks.deleteConfirmLabel')}
          </label>
          <input
            id="delete-notebook-title"
            className="text-input"
            data-autofocus
            autoComplete="off"
            value={confirmation}
            onChange={(event) => setConfirmation(event.target.value)}
            placeholder={title}
            disabled={pending}
          />
        </div>

        {failure && (
          <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
            {failure.message}
          </p>
        )}

        <div className="flex justify-end gap-2">
          <button className="btn btn--text" type="button" onClick={onClose} disabled={pending}>
            {t('notebooks.cancel')}
          </button>
          <button
            className="btn btn--filled bg-error text-white hover:bg-error/90 disabled:opacity-50"
            type="submit"
            disabled={!matches || pending}
          >
            {t('notebooks.deleteConfirmButton')}
          </button>
        </div>
      </form>
    </Modal>
  );
}
