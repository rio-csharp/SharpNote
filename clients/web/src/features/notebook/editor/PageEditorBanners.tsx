import type { ReactNode } from 'react';
import type { Draft } from '@core/drafts/draft-storage';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator, type MessageKey } from '@core/i18n/translator';

interface PageEditorBannersProps {
  pageSlug: string;
  effectiveEditing: boolean;
  canWrite: boolean;
  canEdit: boolean;
  blocksVerified: boolean;
  syncFailed: boolean;
  onReloadSync: () => void;
  draft: Draft | null | undefined;
  draftFailed: boolean;
  draftConflict: boolean;
  invalidDraft: boolean;
  onRestoreDraft: () => void;
  onDiscardDraftClick: () => void;
  saveError: unknown;
  saveValidationMessage: string | null;
  conflictFailure: boolean;
  onDownloadLocalDraft: () => void;
  onReloadLatest: () => void;
  exportError: string | null;
  audioErrorKey: MessageKey | null;
  onClearAudioError: () => void;
  showEmptyReadState: boolean;
  emptyContentFallback: ReactNode;
}

export function PageEditorBanners({
  pageSlug,
  effectiveEditing,
  canWrite,
  canEdit,
  blocksVerified,
  syncFailed,
  onReloadSync,
  draft,
  draftFailed,
  draftConflict,
  invalidDraft,
  onRestoreDraft,
  onDiscardDraftClick,
  saveError,
  saveValidationMessage,
  conflictFailure,
  onDownloadLocalDraft,
  onReloadLatest,
  exportError,
  audioErrorKey,
  onClearAudioError,
  showEmptyReadState,
  emptyContentFallback,
}: PageEditorBannersProps) {
  const t = useTranslator();

  return (
    <>
      {syncFailed && (
        <div role="alert" className="flex items-center justify-between gap-2 text-sm">
          {t('editor.syncFailed')}
          <button type="button" className="btn btn--tonal" onClick={onReloadSync}>
            {t('editor.reloadLatest')}
          </button>
        </div>
      )}

      {draftFailed && <p role="alert">{t('editor.draft.storageError')}</p>}

      {draft && !effectiveEditing && canWrite && (
        <div
          className="flex flex-wrap items-center gap-3 rounded-xl bg-card px-4 py-3 text-sm"
          role="status"
        >
          <span>
            {t(
              invalidDraft
                ? 'editor.draft.invalid'
                : draftConflict
                  ? 'editor.draft.conflict'
                  : 'editor.draft.available',
            )}
          </span>
          {!draftConflict && !invalidDraft && (
            <button
              className="btn btn--tonal"
              type="button"
              disabled={!blocksVerified}
              onClick={onRestoreDraft}
            >
              {t('editor.draft.restore')}
            </button>
          )}
          <a
            className="btn btn--tonal"
            download={`${pageSlug}.draft.json`}
            href={`data:application/json;charset=utf-8,${encodeURIComponent(draft.content)}`}
          >
            {t('editor.draft.download')}
          </a>
          <button type="button" onClick={onDiscardDraftClick}>
            {t('editor.draft.discard')}
          </button>
        </div>
      )}

      {(saveError !== null || saveValidationMessage !== null) && (
        <div
          className="flex flex-wrap items-center justify-between gap-2 rounded-xl bg-error-soft px-3.5 py-2.5 text-sm text-on-error-soft"
          role="alert"
        >
          <span>{saveValidationMessage ?? describeProblem(saveError, t).message}</span>
          {conflictFailure && (
            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                className="btn btn--tonal h-7 px-2.5 text-xs"
                onClick={onDownloadLocalDraft}
              >
                {t('editor.draft.download')}
              </button>
              <button
                type="button"
                className="btn btn--tonal h-7 px-2.5 text-xs"
                onClick={onReloadLatest}
              >
                {t('editor.reloadLatest')}
              </button>
            </div>
          )}
        </div>
      )}

      {exportError && (
        <p className="rounded-xl bg-error-soft px-3.5 py-2 text-sm text-on-error-soft" role="alert">
          {exportError}
        </p>
      )}

      {audioErrorKey && (
        <div
          className="flex items-center justify-between gap-2 rounded-xl bg-error-soft px-3.5 py-2 text-sm text-on-error-soft"
          role="alert"
        >
          <span>{t(audioErrorKey)}</span>
          <button
            type="button"
            className="btn btn--text h-6 px-2 text-xs"
            onClick={onClearAudioError}
          >
            {t('notebooks.close')}
          </button>
        </div>
      )}

      {showEmptyReadState &&
        (emptyContentFallback ?? (
          <div className="flex flex-col items-center gap-2 rounded-2xl border border-dashed border-line-strong/40 bg-card/45 px-6 py-14 text-center">
            <p className="text-sm font-medium text-ink">{t('editor.emptyDocument')}</p>
            {canEdit && <p className="text-xs text-muted">{t('editor.emptyDocumentHint')}</p>}
          </div>
        ))}
    </>
  );
}
