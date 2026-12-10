import { useState, type ChangeEvent, type FormEvent } from 'react';
import type { MarkdownImportMode } from '@core/blocks/block-api';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { Modal } from '@core/ui/Modal';

export interface MarkdownImportModalProps {
  open: boolean;
  pending: boolean;
  error: unknown;
  onClose: () => void;
  onSubmit: (markdown: string, mode: MarkdownImportMode) => void;
}

export function MarkdownImportModal({
  open,
  pending,
  error,
  onClose,
  onSubmit,
}: MarkdownImportModalProps) {
  const t = useTranslator();
  const [markdown, setMarkdown] = useState('');
  const [mode, setMode] = useState<MarkdownImportMode>('replace');
  const [validationError, setValidationError] = useState<string | null>(null);

  async function handleFileChange(event: ChangeEvent<HTMLInputElement>): Promise<void> {
    const file = event.target.files?.[0];
    if (!file) return;
    const text = await file.text();
    setMarkdown(text);
    setValidationError(null);
  }

  function handleSubmit(event: FormEvent): void {
    event.preventDefault();
    if (markdown.trim().length === 0) {
      setValidationError(t('editor.importEmpty'));
      return;
    }
    setValidationError(null);
    onSubmit(markdown, mode);
  }

  const serverError = error ? describeProblem(error, t).message : null;

  if (!open) {
    return null;
  }

  return (
    <Modal title={t('editor.importModalTitle')} onClose={onClose}>
      <form className="flex flex-col gap-4" onSubmit={handleSubmit}>
        <div className="flex flex-col gap-1.5">
          <span className="text-xs font-medium text-muted">{t('editor.importModeLabel')}</span>
          <div className="flex gap-2">
            <label className="flex flex-1 cursor-pointer items-center gap-2 rounded-xl border border-line-strong/40 bg-surface-soft px-3 py-2 text-xs text-ink">
              <input
                type="radio"
                name="import-mode"
                value="replace"
                checked={mode === 'replace'}
                onChange={() => setMode('replace')}
                className="accent-primary"
              />
              <span>{t('editor.importModeReplace')}</span>
            </label>
            <label className="flex flex-1 cursor-pointer items-center gap-2 rounded-xl border border-line-strong/40 bg-surface-soft px-3 py-2 text-xs text-ink">
              <input
                type="radio"
                name="import-mode"
                value="append"
                checked={mode === 'append'}
                onChange={() => setMode('append')}
                className="accent-primary"
              />
              <span>{t('editor.importModeAppend')}</span>
            </label>
          </div>
          {mode === 'replace' && (
            <p className="text-xs text-muted">{t('editor.importReplaceWarn')}</p>
          )}
        </div>

        <div className="flex flex-col gap-1.5">
          <label className="text-xs font-medium text-muted" htmlFor="md-import-file">
            {t('editor.importFileLabel')}
          </label>
          <input
            id="md-import-file"
            type="file"
            accept=".md,.markdown,text/markdown,text/plain"
            onChange={(e) => void handleFileChange(e)}
            className="text-xs text-muted file:mr-3 file:cursor-pointer file:rounded-lg file:border-0 file:bg-primary/14 file:px-3 file:py-1.5 file:text-xs file:font-medium file:text-primary hover:file:bg-primary/22"
          />
        </div>

        <div className="flex flex-col gap-1.5">
          <label className="text-xs font-medium text-muted" htmlFor="md-import-text">
            {t('editor.importTextLabel')}
          </label>
          <textarea
            id="md-import-text"
            rows={8}
            value={markdown}
            onChange={(e) => {
              setMarkdown(e.target.value);
              if (validationError) setValidationError(null);
            }}
            placeholder={t('editor.importTextPlaceholder')}
            className="w-full resize-y rounded-xl border border-line-strong bg-surface-soft p-3 font-mono text-xs text-ink outline-none placeholder:text-muted focus:border-primary focus:bg-card"
          />
        </div>

        {(validationError ?? serverError) && (
          <p className="rounded-xl bg-error-soft px-3 py-2 text-xs text-on-error-soft" role="alert">
            {validationError ?? serverError}
          </p>
        )}

        <div className="flex justify-end gap-2">
          <button
            type="button"
            className="btn btn--text"
            disabled={pending}
            onClick={onClose}
          >
            {t('editor.cancel')}
          </button>
          <button type="submit" className="btn btn--filled" disabled={pending}>
            {pending ? t('editor.importing') : t('editor.importSubmit')}
          </button>
        </div>
      </form>
    </Modal>
  );
}
