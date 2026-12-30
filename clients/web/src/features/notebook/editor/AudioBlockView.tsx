import { NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { useAudioPlayerStore } from '@core/media/audio-player-store';
import { formatTimestamp } from '@core/media/subtitle-parser';
import {
  useEditorLocalDirty,
  useEditorSaveFlush,
  useMediaAccess,
  useMediaUrl,
} from '@core/media/use-media-url';
import { AudioBlockEditForm } from './AudioBlockEditForm';
import { useEditorMediaUpload } from './use-editor-media-upload';
import { useSubtitles } from './use-subtitles';

const PLAYBACK_RATES = [0.75, 1, 1.25, 1.5] as const;

export function AudioBlockView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const idPrefix = useId();
  const rawUrl: unknown = node.attrs['url'];
  const rawTitle: unknown = node.attrs['title'];
  const rawSubtitleUrl: unknown = node.attrs['subtitleUrl'];
  const rawCaption: unknown = node.attrs['caption'];
  const url = typeof rawUrl === 'string' ? rawUrl : '';
  const title = typeof rawTitle === 'string' ? rawTitle : '';
  const subtitleUrl = typeof rawSubtitleUrl === 'string' ? rawSubtitleUrl : '';
  const caption = typeof rawCaption === 'string' ? rawCaption : '';
  const { url: playableAudioUrl, restricted: audioRestricted } = useMediaAccess(url);
  const resolvedSubtitleUrl = useMediaUrl(subtitleUrl);

  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });

  const [editing, setEditing] = useState(editable && url.length === 0);
  const [urlDraft, setUrlDraft] = useState(url);
  const [titleDraft, setTitleDraft] = useState(title);
  const [subtitleUrlDraft, setSubtitleUrlDraft] = useState(subtitleUrl);
  const [captionDraft, setCaptionDraft] = useState(caption);
  const urlDraftRef = useRef(urlDraft);
  const titleDraftRef = useRef(titleDraft);
  const subtitleUrlDraftRef = useRef(subtitleUrlDraft);
  const captionDraftRef = useRef(captionDraft);
  useEffect(() => {
    urlDraftRef.current = urlDraft;
    titleDraftRef.current = titleDraft;
    subtitleUrlDraftRef.current = subtitleUrlDraft;
    captionDraftRef.current = captionDraft;
  }, [urlDraft, titleDraft, subtitleUrlDraft, captionDraft]);

  const {
    inputRef: audioFileRef,
    uploading: uploadingAudio,
    error: audioUploadError,
    clearError: clearAudioUploadError,
    upload: uploadAudio,
  } = useEditorMediaUpload({ editor, kind: 'audio' });
  const {
    inputRef: subtitleFileRef,
    uploading: uploadingSubtitle,
    error: subtitleUploadError,
    clearError: clearSubtitleUploadError,
    upload: uploadSubtitle,
  } = useEditorMediaUpload({ editor, kind: 'subtitle' });
  const audioRef = useRef<HTMLAudioElement>(null);

  const [isPlaying, setIsPlaying] = useState(false);
  const [currentTime, setCurrentTime] = useState(0);
  const [duration, setDuration] = useState(0);
  const [rateIndex, setRateIndex] = useState(1);
  const [subtitleExpanded, setSubtitleExpanded] = useState(false);

  const { cues, subtitleError, activeCueIndex, activeCue } = useSubtitles(
    resolvedSubtitleUrl,
    currentTime,
  );

  const claimExternal = useAudioPlayerStore((s) => s.claimExternal);
  const releaseExternal = useAudioPlayerStore((s) => s.releaseExternal);
  const playerId = `audio-block:${idPrefix}`;

  useEffect(() => {
    return () => {
      releaseExternal(playerId);
    };
  }, [playerId, releaseExternal]);

  useEditorLocalDirty(
    editable &&
      editing &&
      (urlDraft !== url ||
        titleDraft !== title ||
        subtitleUrlDraft !== subtitleUrl ||
        captionDraft !== caption),
  );

  function openEditForm(): void {
    setUrlDraft(url);
    setTitleDraft(title);
    setSubtitleUrlDraft(subtitleUrl);
    setCaptionDraft(caption);
    clearAudioUploadError();
    clearSubtitleUploadError();
    setEditing(true);
  }

  function save(): void {
    updateAttributes({
      url: urlDraftRef.current.trim(),
      title: titleDraftRef.current.trim() || null,
      subtitleUrl: subtitleUrlDraftRef.current.trim() || null,
      caption: captionDraftRef.current.trim() || null,
    });
    setEditing(false);
  }

  useEditorSaveFlush(editable && editing, save);

  function togglePlay(): void {
    const audio = audioRef.current;
    if (!audio) {
      return;
    }
    if (isPlaying) {
      audio.pause();
      setIsPlaying(false);
      releaseExternal(playerId);
    } else {
      claimExternal(playerId, () => {
        audio.pause();
        setIsPlaying(false);
      });
      void audio.play().then(
        () => setIsPlaying(true),
        () => {
          setIsPlaying(false);
          releaseExternal(playerId);
        },
      );
    }
  }

  function seekTo(seconds: number, autoPlay = false): void {
    const audio = audioRef.current;
    if (!audio) {
      return;
    }
    audio.currentTime = seconds;
    setCurrentTime(seconds);
    if (autoPlay && !isPlaying) {
      claimExternal(playerId, () => {
        audio.pause();
        setIsPlaying(false);
      });
      void audio.play().then(
        () => setIsPlaying(true),
        () => {
          setIsPlaying(false);
          releaseExternal(playerId);
        },
      );
    }
  }

  function cyclePlaybackRate(): void {
    const nextIndex = (rateIndex + 1) % PLAYBACK_RATES.length;
    setRateIndex(nextIndex);
    if (audioRef.current) {
      audioRef.current.playbackRate = PLAYBACK_RATES[nextIndex]!;
    }
  }

  return (
    <NodeViewWrapper className="sn-audio-block my-4" contentEditable={false}>
      {editable && editing ? (
        <AudioBlockEditForm
          idPrefix={idPrefix}
          audioFileRef={audioFileRef}
          subtitleFileRef={subtitleFileRef}
          uploadingAudio={uploadingAudio}
          uploadingSubtitle={uploadingSubtitle}
          uploadError={audioUploadError ?? subtitleUploadError}
          urlDraft={urlDraft}
          subtitleUrlDraft={subtitleUrlDraft}
          titleDraft={titleDraft}
          captionDraft={captionDraft}
          onAudioFileSelected={(file) => {
            clearSubtitleUploadError();
            void uploadAudio(file, (uploaded) => {
              const nextTitle =
                titleDraftRef.current.trim() || uploaded.fileName.replace(/\.[^.]+$/, '');
              setUrlDraft(uploaded.url);
              if (!titleDraftRef.current.trim()) {
                setTitleDraft(nextTitle);
              }
              updateAttributes({
                url: uploaded.url,
                title: nextTitle || null,
                subtitleUrl: subtitleUrlDraftRef.current.trim() || null,
                caption: captionDraftRef.current.trim() || null,
              });
            });
          }}
          onSubtitleFileSelected={(file) => {
            clearAudioUploadError();
            void uploadSubtitle(file, (uploaded) => {
              setSubtitleUrlDraft(uploaded.url);
              updateAttributes({
                url: urlDraftRef.current.trim(),
                title: titleDraftRef.current.trim() || null,
                subtitleUrl: uploaded.url,
                caption: captionDraftRef.current.trim() || null,
              });
            });
          }}
          onUrlChange={setUrlDraft}
          onSubtitleUrlChange={setSubtitleUrlDraft}
          onTitleChange={setTitleDraft}
          onCaptionChange={setCaptionDraft}
          onCancel={() => {
            setUrlDraft(url);
            setTitleDraft(title);
            setSubtitleUrlDraft(subtitleUrl);
            setCaptionDraft(caption);
            setEditing(false);
          }}
          onSave={save}
        />
      ) : url && audioRestricted ? (
        <div className="flex flex-col items-center gap-1.5 rounded-2xl border border-dashed border-line-strong/45 bg-card/60 px-4 py-5 text-center">
          <span className="text-base" aria-hidden="true">
            🔒
          </span>
          {title && <p className="text-xs font-medium text-ink">{title}</p>}
          <p className="text-xs text-muted">{t('editor.mediaRestricted')}</p>
          {editable && (
            <button
              type="button"
              onClick={openEditForm}
              className="btn btn--tonal mt-1 h-7 px-2.5 text-xs"
            >
              {t('editor.audioEdit')}
            </button>
          )}
        </div>
      ) : url ? (
        <div className="group rounded-2xl border border-line-strong/35 bg-card/85 p-3.5 shadow-xs">
          <audio
            ref={audioRef}
            src={playableAudioUrl || undefined}
            preload="metadata"
            onLoadedMetadata={(e) => setDuration(e.currentTarget.duration || 0)}
            onTimeUpdate={(e) => setCurrentTime(e.currentTarget.currentTime)}
            onEnded={() => {
              setIsPlaying(false);
              releaseExternal(playerId);
            }}
          />

          <div className="flex items-center gap-3">
            <button
              type="button"
              onClick={togglePlay}
              aria-label={isPlaying ? t('editor.audioStop') : t('editor.audioPlay')}
              className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-primary text-sm text-white transition-opacity hover:opacity-90"
            >
              {isPlaying ? '❚❚' : '▶'}
            </button>

            <div className="flex min-w-0 flex-1 flex-col gap-1">
              {title && <div className="truncate text-sm font-medium text-ink">{title}</div>}
              <div className="flex items-center gap-2">
                <input
                  type="range"
                  min={0}
                  max={duration > 0 ? duration : 0}
                  step={0.1}
                  value={Math.min(currentTime, duration || 0)}
                  onChange={(e) => seekTo(Number(e.target.value))}
                  aria-label={t('editor.audioProgress')}
                  className="h-1.5 flex-1 cursor-pointer accent-primary"
                />
                <span className="shrink-0 font-mono text-[11px] text-muted">
                  {formatTimestamp(currentTime)} / {formatTimestamp(duration)}
                </span>
              </div>
            </div>

            <button
              type="button"
              onClick={cyclePlaybackRate}
              className="btn btn--tonal h-7 px-2 font-mono text-xs"
              title={t('editor.audioSpeed')}
            >
              {PLAYBACK_RATES[rateIndex]}x
            </button>

            {subtitleUrl && (
              <button
                type="button"
                onClick={() => setSubtitleExpanded((prev) => !prev)}
                className={`btn h-7 px-2 text-xs ${subtitleExpanded ? 'btn--filled' : 'btn--tonal'}`}
                title={t('editor.subtitleToggle')}
              >
                CC
              </button>
            )}

            {editable && (
              <button
                type="button"
                onClick={openEditForm}
                className="btn btn--text h-7 px-2 text-xs opacity-0 transition-opacity group-hover:opacity-100 focus:opacity-100"
              >
                {t('editor.audioEdit')}
              </button>
            )}
          </div>

          {subtitleUrl && !subtitleExpanded && activeCue && (
            <div className="mt-2.5 rounded-xl bg-surface-subtle/70 px-3 py-2 text-center text-sm text-ink">
              {activeCue.text}
            </div>
          )}

          {subtitleUrl && subtitleExpanded && (
            <div className="mt-3 max-h-60 overflow-y-auto rounded-xl border border-line-strong/25 bg-surface-subtle/40 p-2">
              {subtitleError ? (
                <p className="px-2 py-1 text-xs text-danger">{t('editor.subtitleLoadError')}</p>
              ) : cues.length === 0 ? (
                <p className="px-2 py-1 text-xs text-muted">{t('editor.subtitleEmpty')}</p>
              ) : (
                <ul className="flex flex-col gap-0.5">
                  {cues.map((cue, index) => {
                    const active = index === activeCueIndex;
                    return (
                      <li key={cue.id}>
                        <button
                          type="button"
                          onClick={() => seekTo(cue.start, true)}
                          className={`flex w-full items-start gap-2.5 rounded-lg px-2.5 py-1.5 text-left text-xs transition-colors ${
                            active
                              ? 'bg-primary/15 font-medium text-primary'
                              : 'text-ink/85 hover:bg-card'
                          }`}
                        >
                          <span className="shrink-0 font-mono text-[11px] text-muted">
                            {formatTimestamp(cue.start)}
                          </span>
                          <span className="whitespace-pre-line">{cue.text}</span>
                        </button>
                      </li>
                    );
                  })}
                </ul>
              )}
            </div>
          )}

          {caption && <p className="mt-2 text-center text-xs text-muted">{caption}</p>}
        </div>
      ) : (
        <button
          type="button"
          disabled={!editable}
          onClick={openEditForm}
          className="flex w-full cursor-pointer items-center justify-center rounded-2xl border border-dashed border-line-strong/50 bg-card/50 py-8 text-sm text-muted transition-colors hover:border-primary/50 hover:text-ink"
        >
          {t('editor.audioPlaceholder')}
        </button>
      )}
    </NodeViewWrapper>
  );
}
