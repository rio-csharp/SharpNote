import type { RefObject } from 'react';
import type { PaletteColor } from '@core/blocks/block-api';
import { useTranslator } from '@core/i18n/translator';
import { PALETTE_COLORS } from './custom-marks';

const COLOR_DOT: Record<PaletteColor, string> = {
  primary: 'bg-primary',
  info: 'bg-info',
  success: 'bg-success',
  warning: 'bg-warning',
  danger: 'bg-error',
  muted: 'bg-muted',
};

export interface LinkSubPanelProps {
  inputRef: RefObject<HTMLInputElement | null>;
  type: 'url' | 'text';
  value: string;
  placeholder: string;
  onChange: (value: string) => void;
  onApply: () => void;
}

export function LinkSubPanel({
  inputRef,
  type,
  value,
  placeholder,
  onChange,
  onApply,
}: LinkSubPanelProps) {
  const t = useTranslator();

  return (
    <div className="flex items-center gap-1.5 border-t border-ink/8 pt-1.5">
      <input
        ref={inputRef}
        type={type}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        onKeyDown={(e) => {
          if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
            e.preventDefault();
            onApply();
          }
        }}
        placeholder={placeholder}
        aria-label={placeholder}
        className="h-7 flex-1 rounded-lg border border-ink/14 bg-surface-soft px-2 text-xs text-ink focus:border-primary focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary"
      />
      <button type="button" className="btn btn--filled h-7 px-2 text-xs" onClick={onApply}>
        {t('notebooks.confirm')}
      </button>
    </div>
  );
}

export interface AudioSubPanelProps {
  inputRef: RefObject<HTMLInputElement | null>;
  fileInputRef: RefObject<HTMLInputElement | null>;
  value: string;
  uploading: boolean;
  error: string | null;
  onChange: (value: string) => void;
  onFileSelected: (file: File | undefined) => void;
  onApply: () => void;
}

export function AudioSubPanel({
  inputRef,
  fileInputRef,
  value,
  uploading,
  error,
  onChange,
  onFileSelected,
  onApply,
}: AudioSubPanelProps) {
  const t = useTranslator();

  return (
    <div className="flex flex-col gap-1.5 border-t border-ink/8 pt-1.5">
      <div className="flex items-center gap-1.5">
        <input
          ref={fileInputRef}
          type="file"
          accept="audio/*"
          className="hidden"
          onChange={(e) => onFileSelected(e.target.files?.[0])}
        />
        <button
          type="button"
          disabled={uploading}
          className="btn btn--tonal h-7 px-2 text-xs"
          onClick={() => fileInputRef.current?.click()}
        >
          {uploading ? t('editor.audioUploading') : t('editor.audioUpload')}
        </button>
        <input
          ref={inputRef}
          type="url"
          value={value}
          onChange={(e) => onChange(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
              e.preventDefault();
              onApply();
            }
          }}
          placeholder={t('editor.audioMarkPrompt')}
          aria-label={t('editor.audioMarkPrompt')}
          className="h-7 flex-1 rounded-lg border border-ink/14 bg-surface-soft px-2 text-xs text-ink focus:border-primary focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary"
        />
        <button type="button" className="btn btn--filled h-7 px-2 text-xs" onClick={onApply}>
          {t('notebooks.confirm')}
        </button>
      </div>
      {error && <p className="text-xs text-danger">{error}</p>}
    </div>
  );
}

export interface ColorPaletteSubPanelProps {
  kind: 'color' | 'highlight';
  onReset: () => void;
  onSelect: (color: PaletteColor) => void;
}

export function ColorPaletteSubPanel({
  kind,
  onReset,
  onSelect,
}: ColorPaletteSubPanelProps) {
  const t = useTranslator();
  const labelPrefix = kind === 'color' ? t('editor.markColor') : t('editor.markHighlight');

  return (
    <div className="flex items-center gap-1.5 border-t border-ink/8 pt-1.5">
      <button
        type="button"
        className="cursor-pointer rounded-md px-1.5 py-0.5 text-xs text-muted hover:bg-ink/8 hover:text-ink"
        onClick={onReset}
      >
        {t('editor.colorDefault')}
      </button>
      {PALETTE_COLORS.map((name) => (
        <button
          key={name}
          type="button"
          aria-label={`${labelPrefix}: ${name}`}
          onClick={() => onSelect(name)}
          className={`h-5 w-5 cursor-pointer rounded-full border border-ink/20 ${COLOR_DOT[name]}`}
        />
      ))}
    </div>
  );
}
