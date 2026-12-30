import type { RefObject } from 'react';
import { useTranslator } from '@core/i18n/translator';

export interface AudioBlockEditFormProps {
  idPrefix: string;
  audioFileRef: RefObject<HTMLInputElement | null>;
  subtitleFileRef: RefObject<HTMLInputElement | null>;
  uploadingAudio: boolean;
  uploadingSubtitle: boolean;
  uploadError: string | null;
  urlDraft: string;
  subtitleUrlDraft: string;
  titleDraft: string;
  captionDraft: string;
  onAudioFileSelected: (file: File | undefined) => void;
  onSubtitleFileSelected: (file: File | undefined) => void;
  onUrlChange: (value: string) => void;
  onSubtitleUrlChange: (value: string) => void;
  onTitleChange: (value: string) => void;
  onCaptionChange: (value: string) => void;
  onCancel: () => void;
  onSave: () => void;
}

export function AudioBlockEditForm({
  idPrefix,
  audioFileRef,
  subtitleFileRef,
  uploadingAudio,
  uploadingSubtitle,
  uploadError,
  urlDraft,
  subtitleUrlDraft,
  titleDraft,
  captionDraft,
  onAudioFileSelected,
  onSubtitleFileSelected,
  onUrlChange,
  onSubtitleUrlChange,
  onTitleChange,
  onCaptionChange,
  onCancel,
  onSave,
}: AudioBlockEditFormProps) {
  const t = useTranslator();

  return (
    <div className="flex flex-col gap-3 rounded-2xl border border-line-strong/40 bg-card/85 p-4">
      <div className="flex flex-wrap items-center gap-2">
        <input
          ref={audioFileRef}
          type="file"
          accept="audio/*"
          className="hidden"
          onChange={(e) => onAudioFileSelected(e.target.files?.[0])}
        />
        <button
          type="button"
          disabled={uploadingAudio}
          onClick={() => audioFileRef.current?.click()}
          className="btn btn--tonal h-8 text-xs"
        >
          {uploadingAudio ? t('editor.audioUploading') : t('editor.audioUpload')}
        </button>

        <input
          ref={subtitleFileRef}
          type="file"
          accept=".srt,.vtt,text/vtt,application/x-subrip"
          className="hidden"
          onChange={(e) => onSubtitleFileSelected(e.target.files?.[0])}
        />
        <button
          type="button"
          disabled={uploadingSubtitle}
          onClick={() => subtitleFileRef.current?.click()}
          className="btn btn--tonal h-8 text-xs"
        >
          {uploadingSubtitle ? t('editor.subtitleUploading') : t('editor.subtitleUpload')}
        </button>
      </div>

      {uploadError && <p className="text-xs text-danger">{uploadError}</p>}

      <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
        <div className="flex flex-col gap-1">
          <label htmlFor={`${idPrefix}-url`} className="text-xs font-medium text-muted">
            {t('editor.audioUrlLabel')}
          </label>
          <input
            id={`${idPrefix}-url`}
            type="url"
            value={urlDraft}
            onChange={(e) => onUrlChange(e.target.value)}
            placeholder="https://... or /api/media/..."
            className="text-input h-9 text-xs"
          />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor={`${idPrefix}-sub`} className="text-xs font-medium text-muted">
            {t('editor.subtitleUrlLabel')}
          </label>
          <input
            id={`${idPrefix}-sub`}
            type="url"
            value={subtitleUrlDraft}
            onChange={(e) => onSubtitleUrlChange(e.target.value)}
            placeholder="https://... or /api/media/..."
            className="text-input h-9 text-xs"
          />
        </div>
      </div>

      <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
        <div className="flex flex-col gap-1">
          <label htmlFor={`${idPrefix}-title`} className="text-xs font-medium text-muted">
            {t('editor.audioTitleLabel')}
          </label>
          <input
            id={`${idPrefix}-title`}
            type="text"
            value={titleDraft}
            onChange={(e) => onTitleChange(e.target.value)}
            className="text-input h-9 text-xs"
          />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor={`${idPrefix}-caption`} className="text-xs font-medium text-muted">
            {t('editor.audioCaptionLabel')}
          </label>
          <input
            id={`${idPrefix}-caption`}
            type="text"
            value={captionDraft}
            onChange={(e) => onCaptionChange(e.target.value)}
            className="text-input h-9 text-xs"
          />
        </div>
      </div>

      <div className="flex justify-end gap-2">
        <button type="button" className="btn btn--text h-8 text-xs" onClick={onCancel}>
          {t('editor.cancel')}
        </button>
        <button type="button" className="btn btn--filled h-8 text-xs" onClick={onSave}>
          {t('notebooks.confirm')}
        </button>
      </div>
    </div>
  );
}
