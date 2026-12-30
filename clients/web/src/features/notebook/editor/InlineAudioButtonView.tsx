import { NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useId, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { useAudioPlayerStore } from '@core/media/audio-player-store';
import {
  useEditorAccessCode,
  useEditorLocalDirty,
  useEditorSaveFlush,
  useMediaAccess,
} from '@core/media/use-media-url';
import { useEditorMediaUpload } from './use-editor-media-upload';

export function InlineAudioButtonView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const instanceId = useId();
  const rawHref: unknown = node.attrs['href'];
  const href = typeof rawHref === 'string' ? rawHref : '';
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });

  const activeId = useAudioPlayerStore((s) => s.activeId);
  const loadingId = useAudioPlayerStore((s) => s.loadingId);
  const toggleInline = useAudioPlayerStore((s) => s.toggleInline);
  const playbackId = `speaker:${instanceId}:${href}`;
  const isPlaying = activeId === playbackId;
  const isLoading = loadingId === playbackId;

  const [editing, setEditing] = useState(editable && href.length === 0);
  const [hrefDraft, setHrefDraft] = useState(href);
  const accessCode = useEditorAccessCode();
  const {
    inputRef: fileInputRef,
    uploading,
    error: uploadError,
    clearError: clearUploadError,
    upload: uploadAudio,
  } = useEditorMediaUpload({ editor, kind: 'audio' });
  useEditorLocalDirty(editable && editing && hrefDraft !== href);
  const { restricted: speakerRestricted } = useMediaAccess(href);

  function save(): void {
    const trimmed = hrefDraft.trim();
    if (trimmed) {
      updateAttributes({ href: trimmed });
      setEditing(false);
    }
  }

  useEditorSaveFlush(editable && editing, save);

  const buttonLabel = editable
    ? t('editor.audioSpeakerEdit')
    : speakerRestricted
      ? t('editor.mediaRestricted')
      : isPlaying
        ? t('editor.audioStop')
        : t('editor.audioPlay');

  return (
    <NodeViewWrapper
      as="span"
      className="sn-inline-audio relative inline-flex items-center align-baseline"
      contentEditable={false}
    >
      <button
        type="button"
        title={buttonLabel}
        aria-label={buttonLabel}
        disabled={!editable && speakerRestricted}
        onClick={(e) => {
          e.preventDefault();
          e.stopPropagation();
          if (editable) {
            setHrefDraft(href);
            clearUploadError();
            setEditing((prev) => !prev);
            return;
          }
          if (href && !speakerRestricted) {
            toggleInline(playbackId, href, accessCode);
          }
        }}
        className={`inline-flex h-6 min-w-6 items-center justify-center rounded-full border px-1.5 text-xs transition-colors ${
          !editable && speakerRestricted
            ? 'cursor-not-allowed border-line-strong/40 bg-card text-muted/70'
            : isPlaying
              ? 'border-primary bg-primary text-white'
              : href
                ? 'border-primary/35 bg-primary/10 text-primary hover:bg-primary/20'
                : 'border-dashed border-line-strong/60 bg-card text-muted'
        }`}
      >
        <span aria-hidden="true">
          {!editable && speakerRestricted ? '🔒' : isLoading ? '…' : isPlaying ? '■' : '🔊'}
        </span>
      </button>

      {editable && editing && (
        <div
          className="absolute top-full left-0 z-30 mt-1.5 flex w-72 flex-col gap-2 rounded-xl border border-line-strong/40 bg-card p-3 shadow-lg"
          onClick={(e) => e.stopPropagation()}
        >
          <div className="flex items-center gap-2">
            <input
              ref={fileInputRef}
              type="file"
              accept="audio/*"
              className="hidden"
              onChange={(e) =>
                void uploadAudio(e.target.files?.[0], (uploaded) => {
                  setHrefDraft(uploaded.url);
                  updateAttributes({ href: uploaded.url });
                  setEditing(false);
                })
              }
            />
            <button
              type="button"
              disabled={uploading}
              onClick={() => fileInputRef.current?.click()}
              className="btn btn--tonal h-7 text-xs"
            >
              {uploading ? t('editor.audioUploading') : t('editor.audioUpload')}
            </button>
          </div>
          {uploadError && <p className="text-xs text-danger">{uploadError}</p>}
          <input
            type="url"
            value={hrefDraft}
            onChange={(e) => setHrefDraft(e.target.value)}
            placeholder="https://... or /api/media/..."
            className="text-input h-8 text-xs"
          />
          <div className="flex justify-end gap-1.5">
            <button
              type="button"
              className="btn btn--text h-7 text-xs"
              onClick={() => setEditing(false)}
            >
              {t('editor.cancel')}
            </button>
            <button type="button" className="btn btn--filled h-7 text-xs" onClick={save}>
              {t('notebooks.confirm')}
            </button>
          </div>
        </div>
      )}
    </NodeViewWrapper>
  );
}
