import { create } from 'zustand';
import type { MessageKey } from '@core/i18n/translator';
import { resolvePlayableMediaUrl } from './use-media-url';

interface AudioPlayerState {
  activeId: string | null;
  loadingId: string | null;
  errorId: string | null;
  errorKey: MessageKey | null;
  toggleInline: (id: string, url: string, accessCode?: string | null) => void;
  claimExternal: (id: string, onStop: () => void) => void;
  releaseExternal: (id: string) => void;
  clearError: () => void;
  stopAll: () => void;
}

let sharedAudio: HTMLAudioElement | null = null;
let activeExternalStop: (() => void) | null = null;
let playbackSeq = 0;

function stopInlineElement(): void {
  if (sharedAudio) {
    sharedAudio.onplaying = null;
    sharedAudio.onended = null;
    sharedAudio.onerror = null;
    sharedAudio.pause();
    sharedAudio.currentTime = 0;
    sharedAudio.removeAttribute('src');
    sharedAudio.load();
  }
}

export const useAudioPlayerStore = create<AudioPlayerState>((set, get) => ({
  activeId: null,
  loadingId: null,
  errorId: null,
  errorKey: null,

  toggleInline(id: string, url: string, accessCode?: string | null) {
    const current = get().activeId;
    if (current === id) {
      playbackSeq += 1;
      stopInlineElement();
      set({ activeId: null, loadingId: null, errorId: null, errorKey: null });
      return;
    }

    playbackSeq += 1;
    const seq = playbackSeq;

    if (activeExternalStop) {
      const stop = activeExternalStop;
      activeExternalStop = null;
      stop();
    }
    stopInlineElement();

    if (typeof Audio === 'undefined') {
      return;
    }

    if (!sharedAudio) {
      sharedAudio = new Audio();
      sharedAudio.preload = 'none';
    }

    const audio = sharedAudio;
    set({ activeId: id, loadingId: id, errorId: null, errorKey: null });

    void resolvePlayableMediaUrl(url, accessCode)
      .then((playableUrl) => {
        if (seq !== playbackSeq) {
          return;
        }

        audio.onplaying = () => {
          if (seq === playbackSeq) {
            set({ loadingId: null });
          }
        };

        audio.onended = () => {
          if (seq === playbackSeq) {
            set({ activeId: null, loadingId: null });
          }
        };

        audio.onerror = () => {
          if (seq === playbackSeq) {
            set({
              activeId: null,
              loadingId: null,
              errorId: id,
              errorKey: 'editor.audioPlayError',
            });
          }
        };

        audio.src = playableUrl;
        return audio.play();
      })
      .catch(() => {
        if (seq === playbackSeq) {
          set({
            activeId: null,
            loadingId: null,
            errorId: id,
            errorKey: 'editor.audioPlayError',
          });
        }
      });
  },

  claimExternal(id: string, onStop: () => void) {
    playbackSeq += 1;
    stopInlineElement();
    if (activeExternalStop && get().activeId !== id) {
      const prevStop = activeExternalStop;
      activeExternalStop = null;
      prevStop();
    }
    activeExternalStop = onStop;
    set({ activeId: id, loadingId: null, errorId: null, errorKey: null });
  },

  releaseExternal(id: string) {
    if (get().activeId === id) {
      activeExternalStop = null;
      set({ activeId: null, loadingId: null });
    }
  },

  clearError() {
    set({ errorId: null, errorKey: null });
  },

  stopAll() {
    playbackSeq += 1;
    stopInlineElement();
    if (activeExternalStop) {
      const stop = activeExternalStop;
      activeExternalStop = null;
      stop();
    }
    set({ activeId: null, loadingId: null, errorId: null, errorKey: null });
  },
}));
