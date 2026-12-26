import { useState, type ChangeEvent, type FormEvent } from 'react';
import type { MarkdownImportMode } from '@core/blocks/block-api';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { Modal } from '@core/ui/Modal';
import type { PageFileFormat } from './EditorHeaderActions';

interface PageImportModalProps {
  format: PageFileFormat;
  pending: boolean;
  error: unknown;
  onClose: () => void;
  onSubmit: (text: string, mode: MarkdownImportMode) => void;
}

const MAX_NATIVE_IMPORT_BYTES = 64 * 1024 * 1024;

export function PageImportModal({
  format,
  pending,
  error,
  onClose,
  onSubmit,
}: PageImportModalProps) {
  const t = useTranslator();
  const native = format === 'native';
  const [content, setContent] = useState('');
  const [reading, setReading] = useState(false);
  const [mode, setMode] = useState<MarkdownImportMode>(native ? 'append' : 'replace');
  const [validationError, setValidationError] = useState<string | null>(null);

  async function handleFileChange(event: ChangeEvent<HTMLInputElement>): Promise<void> {
    const file = event.target.files?.[0];
    setContent('');
    setValidationError(null);
    if (!file) return;
    if (native && file.size > MAX_NATIVE_IMPORT_BYTES) {
      setValidationError(t('editor.importTooLarge'));
      return;
    }
    setReading(true);
    try {
      setContent(await file.text());
    } catch {
      setValidationError(t('editor.importReadFailed'));
    } finally {
      setReading(false);
    }
  }

  function handleSubmit(event: FormEvent): void {
    event.preventDefault();
    if (reading || pending) return;
    if (!content.trim()) {
      setValidationError(t(native ? 'editor.importNativeFile' : 'editor.importEmpty'));
      return;
    }
    if (native) {
      const payloadBytes = new Blob([JSON.stringify({ document: content, mode })]).size;
      if (payloadBytes > MAX_NATIVE_IMPORT_BYTES) {
        setValidationError(t('editor.importTooLarge'));
        return;
      }
    }
    setValidationError(null);
    onSubmit(content, mode);
  }

  const serverError = error ? describeProblem(error, t).message : null;

  return (
    <Modal
      title={t(native ? 'editor.importNative' : 'editor.importModalTitle')}
      onClose={() => !pending && onClose()}
    >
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
            {t(native ? 'editor.importNativeFile' : 'editor.importFileLabel')}
          </label>
          <input
            id="md-import-file"
            type="file"
            accept={native ? '.sharpnote' : '.md,.markdown,text/markdown,text/plain'}
            disabled={reading || pending}
            onChange={(e) => void handleFileChange(e)}
            className="text-xs text-muted file:mr-3 file:cursor-pointer file:rounded-lg file:border-0 file:bg-primary/14 file:px-3 file:py-1.5 file:text-xs file:font-medium file:text-primary hover:file:bg-primary/22"
          />
        </div>

        {native ? (
          <p className="text-xs text-muted">{t('editor.nativeDescription')}</p>
        ) : (
          <div className="flex flex-col gap-1.5">
            <label className="text-xs font-medium text-muted" htmlFor="md-import-text">
              {t('editor.importTextLabel')}
            </label>
            <textarea
              id="md-import-text"
              rows={8}
              value={content}
              disabled={reading || pending}
              onChange={(e) => {
                setContent(e.target.value);
                if (validationError) setValidationError(null);
              }}
              placeholder={t('editor.importTextPlaceholder')}
              className="w-full resize-y rounded-xl border border-line-strong bg-surface-soft p-3 font-mono text-xs text-ink outline-none placeholder:text-muted focus:border-primary focus:bg-card"
            />
          </div>
        )}

        {(validationError ?? serverError) && (
          <p className="rounded-xl bg-error-soft px-3 py-2 text-xs text-on-error-soft" role="alert">
            {validationError ?? serverError}
          </p>
        )}

        <div className="flex justify-end gap-2">
          <button type="button" className="btn btn--text" disabled={pending} onClick={onClose}>
            {t('editor.cancel')}
          </button>
          <button
            type="submit"
            className="btn btn--filled"
            disabled={pending || reading || (native && !content.trim())}
          >
            {pending ? t('editor.importing') : t('editor.importSubmit')}
          </button>
        </div>
      </form>
    </Modal>
  );
}
