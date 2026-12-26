import { NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useEffect, useId, useMemo, useRef, useState } from 'react';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { useAudioPlayerStore } from '@core/media/audio-player-store';
import { mediaApi } from '@core/media/media-api';
import {
  useEditorAccessCode,
  useEditorActiveUpload,
  useEditorLocalDirty,
  useEditorNotebookId,
  useEditorSaveFlush,
  useMediaAccess,
  useMediaUrl,
} from '@core/media/use-media-url';
import {
  findActiveCueIndex,
  formatTimestamp,
  parseSubtitles,
  type SubtitleCue,
} from '@core/media/subtitle-parser';

const PLAYBACK_RATES = [0.75, 1, 1.25, 1.5] as const;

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
  const [uploading, setUploading] = useState(false);
  const [uploadError, setUploadError] = useState<string | null>(null);
  const mountedRef = useRef(true);
  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const accessCode = useEditorAccessCode();
  const notebookId = useEditorNotebookId();
  useEditorLocalDirty(editable && editing && hrefDraft !== href);
  useEditorActiveUpload(uploading);
  const { restricted: speakerRestricted } = useMediaAccess(href);

  async function handleFileChange(file: File | undefined): Promise<void> {
    if (!file) {
      return;
    }

    setUploading(true);
    setUploadError(null);
    try {
      const uploaded = await mediaApi.upload(file, 'audio', notebookId);
      if (!mountedRef.current || editor.isDestroyed || !editor.isEditable) {
        return;
      }
      setHrefDraft(uploaded.url);
      updateAttributes({ href: uploaded.url });
      setEditing(false);
    } catch (error) {
      if (mountedRef.current) {
        setUploadError(describeProblem(error, t).message);
      }
    } finally {
      if (mountedRef.current) {
        setUploading(false);
      }
      if (fileInputRef.current) {
        fileInputRef.current.value = '';
      }
    }
  }

  function save(): void {
    const trimmed = hrefDraft.trim();
    if (trimmed) {
      updateAttributes({ href: trimmed });
      setEditing(false);
    }
  }

  useEditorSaveFlush(editable && editing, save);

  return (
    <NodeViewWrapper as="span" className="sn-inline-audio relative inline-flex items-center align-baseline" contentEditable={false}>
      <button
        type="button"
        title={
          editable
            ? t('editor.audioSpeakerEdit')
            : speakerRestricted
              ? t('editor.mediaRestricted')
              : isPlaying
                ? t('editor.audioStop')
                : t('editor.audioPlay')
        }
        aria-label={
          editable
            ? t('editor.audioSpeakerEdit')
            : speakerRestricted
              ? t('editor.mediaRestricted')
              : isPlaying
                ? t('editor.audioStop')
                : t('editor.audioPlay')
        }
        disabled={!editable && speakerRestricted}
        onClick={(e) => {
          e.preventDefault();
          e.stopPropagation();
          if (editable) {
            setHrefDraft(href);
            setUploadError(null);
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
              onChange={(e) => void handleFileChange(e.target.files?.[0])}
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
  const notebookId = useEditorNotebookId();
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
  const [uploadingAudio, setUploadingAudio] = useState(false);
  const [uploadingSubtitle, setUploadingSubtitle] = useState(false);
  const [uploadError, setUploadError] = useState<string | null>(null);

  const audioFileRef = useRef<HTMLInputElement>(null);
  const subtitleFileRef = useRef<HTMLInputElement>(null);
  const audioRef = useRef<HTMLAudioElement>(null);

  const [isPlaying, setIsPlaying] = useState(false);
  const [currentTime, setCurrentTime] = useState(0);
  const [duration, setDuration] = useState(0);
  const [rateIndex, setRateIndex] = useState(1);
  const [subtitleState, setSubtitleState] = useState<{
    url: string;
    cues: SubtitleCue[];
    error: boolean;
  }>({ url: '', cues: [], error: false });
  const [subtitleExpanded, setSubtitleExpanded] = useState(false);

  const cues = useMemo(
    () => (subtitleState.url === resolvedSubtitleUrl ? subtitleState.cues : []),
    [subtitleState, resolvedSubtitleUrl],
  );
  const subtitleError = subtitleState.url === resolvedSubtitleUrl && subtitleState.error;

  const claimExternal = useAudioPlayerStore((s) => s.claimExternal);
  const releaseExternal = useAudioPlayerStore((s) => s.releaseExternal);
  const playerId = `audio-block:${idPrefix}`;

  useEffect(() => {
    return () => {
      releaseExternal(playerId);
    };
  }, [playerId, releaseExternal]);

  useEffect(() => {
    if (!resolvedSubtitleUrl) {
      return;
    }

    const controller = new AbortController();
    fetch(resolvedSubtitleUrl, { signal: controller.signal })
      .then((res) => {
        if (!res.ok) {
          throw new Error('Subtitle load failed');
        }
        return res.text();
      })
      .then((text) => {
        setSubtitleState({ url: resolvedSubtitleUrl, cues: parseSubtitles(text), error: false });
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === 'AbortError') {
          return;
        }
        setSubtitleState({ url: resolvedSubtitleUrl, cues: [], error: true });
      });

    return () => controller.abort();
  }, [resolvedSubtitleUrl]);

  const activeCueIndex = useMemo(
    () => findActiveCueIndex(cues, currentTime),
    [cues, currentTime],
  );
  const activeCue = activeCueIndex >= 0 ? cues[activeCueIndex] : null;
  const blockMountedRef = useRef(true);
  useEffect(() => {
    blockMountedRef.current = true;
    return () => {
      blockMountedRef.current = false;
    };
  }, []);
  useEditorLocalDirty(
    editable &&
      editing &&
      (urlDraft !== url ||
        titleDraft !== title ||
        subtitleUrlDraft !== subtitleUrl ||
        captionDraft !== caption),
  );
  useEditorActiveUpload(uploadingAudio || uploadingSubtitle);

  async function handleAudioUpload(file: File | undefined): Promise<void> {
    if (!file) {
      return;
    }
    setUploadingAudio(true);
    setUploadError(null);
    try {
      const uploaded = await mediaApi.upload(file, 'audio', notebookId);
      if (!blockMountedRef.current || editor.isDestroyed || !editor.isEditable) {
        return;
      }
      const nextTitle = titleDraftRef.current.trim() || uploaded.fileName.replace(/\.[^.]+$/, '');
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
    } catch (error) {
      if (blockMountedRef.current) {
        setUploadError(describeProblem(error, t).message);
      }
    } finally {
      if (blockMountedRef.current) {
        setUploadingAudio(false);
      }
      if (audioFileRef.current) {
        audioFileRef.current.value = '';
      }
    }
  }

  async function handleSubtitleUpload(file: File | undefined): Promise<void> {
    if (!file) {
      return;
    }
    setUploadingSubtitle(true);
    setUploadError(null);
    try {
      const uploaded = await mediaApi.upload(file, 'subtitle', notebookId);
      if (!blockMountedRef.current || editor.isDestroyed || !editor.isEditable) {
        return;
      }
      setSubtitleUrlDraft(uploaded.url);
      updateAttributes({
        url: urlDraftRef.current.trim(),
        title: titleDraftRef.current.trim() || null,
        subtitleUrl: uploaded.url,
        caption: captionDraftRef.current.trim() || null,
      });
    } catch (error) {
      if (blockMountedRef.current) {
        setUploadError(describeProblem(error, t).message);
      }
    } finally {
      if (blockMountedRef.current) {
        setUploadingSubtitle(false);
      }
      if (subtitleFileRef.current) {
        subtitleFileRef.current.value = '';
      }
    }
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
        <div className="flex flex-col gap-3 rounded-2xl border border-line-strong/40 bg-card/85 p-4">
          <div className="flex flex-wrap items-center gap-2">
            <input
              ref={audioFileRef}
              type="file"
              accept="audio/*"
              className="hidden"
              onChange={(e) => void handleAudioUpload(e.target.files?.[0])}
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
              onChange={(e) => void handleSubtitleUpload(e.target.files?.[0])}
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
                onChange={(e) => setUrlDraft(e.target.value)}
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
                onChange={(e) => setSubtitleUrlDraft(e.target.value)}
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
                onChange={(e) => setTitleDraft(e.target.value)}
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
                onChange={(e) => setCaptionDraft(e.target.value)}
                className="text-input h-9 text-xs"
              />
            </div>
          </div>

          <div className="flex justify-end gap-2">
            <button
              type="button"
              className="btn btn--text h-8 text-xs"
              onClick={() => {
                setUrlDraft(url);
                setTitleDraft(title);
                setSubtitleUrlDraft(subtitleUrl);
                setCaptionDraft(caption);
                setEditing(false);
              }}
            >
              {t('editor.cancel')}
            </button>
            <button type="button" className="btn btn--filled h-8 text-xs" onClick={save}>
              {t('notebooks.confirm')}
            </button>
          </div>
        </div>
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
              onClick={() => {
                setUrlDraft(url);
                setTitleDraft(title);
                setSubtitleUrlDraft(subtitleUrl);
                setCaptionDraft(caption);
                setUploadError(null);
                setEditing(true);
              }}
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
                onClick={() => {
                  setUrlDraft(url);
                  setTitleDraft(title);
                  setSubtitleUrlDraft(subtitleUrl);
                  setCaptionDraft(caption);
                  setUploadError(null);
                  setEditing(true);
                }}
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
          onClick={() => setEditing(true)}
          className="flex w-full cursor-pointer items-center justify-center rounded-2xl border border-dashed border-line-strong/50 bg-card/50 py-8 text-sm text-muted transition-colors hover:border-primary/50 hover:text-ink"
        >
          {t('editor.audioPlaceholder')}
        </button>
      )}
    </NodeViewWrapper>
  );
}
