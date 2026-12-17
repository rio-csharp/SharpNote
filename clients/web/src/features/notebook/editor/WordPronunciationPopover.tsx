import { useEffect, useRef, useState } from 'react';
import type { WordPronunciationResponse } from '@core/api';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { useAudioPlayerStore } from '@core/media/audio-player-store';
import { pronunciationApi } from '@core/media/pronunciation-api';

export interface WordPopoverTarget {
  word: string;
  top: number;
  left: number;
}

export interface WordPronunciationPopoverProps {
  target: WordPopoverTarget;
  onClose: () => void;
}

export function WordPronunciationPopover({ target, onClose }: WordPronunciationPopoverProps) {
  const t = useTranslator();
  const cardRef = useRef<HTMLDivElement>(null);
  const toggleInline = useAudioPlayerStore((s) => s.toggleInline);
  const activeId = useAudioPlayerStore((s) => s.activeId);

  const normalized = target.word.trim().toLowerCase();
  const playbackId = `pronunciation:${normalized}`;
  const isPlaying = activeId === playbackId;

  const [state, setState] = useState<{
    word: string;
    data: WordPronunciationResponse | null;
    error: string | null;
  }>({ word: '', data: null, error: null });

  const loading = state.word !== normalized;
  const data = state.word === normalized ? state.data : null;
  const error = state.word === normalized ? state.error : null;

  useEffect(() => {
    let cancelled = false;
    void pronunciationApi.lookup(normalized).then(
      (res) => {
        if (!cancelled) {
          setState({ word: normalized, data: res, error: null });
        }
      },
      (err: unknown) => {
        if (!cancelled) {
          setState({ word: normalized, data: null, error: describeProblem(err, t).message });
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [normalized, t]);

  useEffect(() => {
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onClose();
      }
    };
    const handlePointerDown = (event: MouseEvent) => {
      if (!(event.target instanceof Node)) {
        return;
      }
      if (cardRef.current?.contains(event.target)) {
        return;
      }
      if (event.target instanceof Element && event.target.closest('span[data-pronunciation]')) {
        return;
      }
      onClose();
    };

    window.addEventListener('keydown', handleKeyDown);
    document.addEventListener('mousedown', handlePointerDown);
    return () => {
      window.removeEventListener('keydown', handleKeyDown);
      document.removeEventListener('mousedown', handlePointerDown);
    };
  }, [onClose]);

  const audioUrl = data?.audioUrl ?? `/api/pronunciations/${encodeURIComponent(normalized)}/audio`;

  return (
    <div
      ref={cardRef}
      style={{ top: target.top, left: target.left }}
      onClick={(e) => e.stopPropagation()}
      role="dialog"
      aria-label={target.word}
      className="menu-pop absolute z-30 flex w-80 max-w-[calc(100vw-2rem)] flex-col gap-2.5 rounded-2xl border border-line-strong/40 bg-elevated p-3.5 shadow-xl backdrop-blur-md"
    >
      <div className="flex items-center justify-between gap-2">
        <div className="flex min-w-0 items-baseline gap-2">
          <span className="truncate text-sm font-semibold text-ink">
            {data?.word ?? target.word}
          </span>
          {data?.phonetic && (
            <span className="shrink-0 font-mono text-xs text-muted">/{data.phonetic}/</span>
          )}
        </div>
        <div className="flex shrink-0 items-center gap-1">
          <button
            type="button"
            title={isPlaying ? t('editor.audioStop') : t('editor.audioPlay')}
            aria-label={isPlaying ? t('editor.audioStop') : t('editor.audioPlay')}
            onClick={() => toggleInline(playbackId, audioUrl)}
            className={`inline-flex h-7 w-7 items-center justify-center rounded-full text-xs transition-colors ${
              isPlaying
                ? 'bg-primary text-white'
                : 'bg-primary/12 text-primary hover:bg-primary/20'
            }`}
          >
            <span aria-hidden="true">{isPlaying ? '■' : '🔊'}</span>
          </button>
          <button
            type="button"
            aria-label={t('notebooks.close')}
            onClick={onClose}
            className="btn btn--icon h-7 w-7 text-xs text-muted"
          >
            ✕
          </button>
        </div>
      </div>

      <div className="max-h-60 overflow-y-auto pr-1">
        {loading ? (
          <p className="text-xs text-muted">{t('editor.pronunciationLoading')}</p>
        ) : error ? (
          <p className="text-xs text-danger">{error}</p>
        ) : data && data.entries.length > 0 ? (
          <div className="flex flex-col gap-2.5">
            {data.entries.map((entry, idx) => (
              <div key={`${entry.partOfSpeech ?? 'entry'}-${idx}`} className="flex flex-col gap-1">
                <div className="flex items-center gap-2">
                  {entry.partOfSpeech && (
                    <span className="rounded-md bg-primary/12 px-1.5 py-0.5 text-[11px] font-medium text-primary">
                      {entry.partOfSpeech}
                    </span>
                  )}
                  {entry.phonetic && entry.phonetic !== data.phonetic && (
                    <span className="font-mono text-[11px] text-muted">/{entry.phonetic}/</span>
                  )}
                </div>
                <ol className="list-decimal space-y-1 pl-4 text-xs leading-relaxed text-ink/90">
                  {entry.definitions.map((def, defIdx) => (
                    <li key={defIdx}>{def}</li>
                  ))}
                </ol>
              </div>
            ))}
          </div>
        ) : (
          <p className="text-xs text-muted">{t('editor.pronunciationNoDefinitions')}</p>
        )}
      </div>
    </div>
  );
}
