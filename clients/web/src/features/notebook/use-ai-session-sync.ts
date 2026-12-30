import { useEffect, useRef, type RefObject } from 'react';

const INTERVAL_MS = 5_000;
const MAX_RETRY_MS = 60_000;

export function useAiSessionSync(
  active: boolean,
  busy: boolean,
  panel: RefObject<HTMLElement | null>,
  sync: (signal: AbortSignal) => Promise<void>,
) {
  const resume = useRef(false);

  useEffect(() => {
    if (!active) {
      resume.current = true;
      return;
    }
    if (busy) return;

    let timer: number | undefined;
    let request: AbortController | null = null;
    let delay = INTERVAL_MS;

    function pause() {
      window.clearTimeout(timer);
      request?.abort();
      request = null;
    }

    async function poll() {
      if (request || document.hidden || !navigator.onLine) return;
      if (panel.current?.checkVisibility?.() === false) {
        timer = window.setTimeout(() => void poll(), INTERVAL_MS);
        return;
      }
      const controller = new AbortController();
      request = controller;
      try {
        await sync(controller.signal);
        delay = INTERVAL_MS;
      } catch {
        delay = Math.min(delay * 2, MAX_RETRY_MS);
      } finally {
        if (request === controller) {
          request = null;
          timer = window.setTimeout(() => void poll(), delay);
        }
      }
    }

    function onAvailabilityChange() {
      if (document.hidden || !navigator.onLine) {
        pause();
      } else {
        window.clearTimeout(timer);
        void poll();
      }
    }

    document.addEventListener('visibilitychange', onAvailabilityChange);
    window.addEventListener('online', onAvailabilityChange);
    window.addEventListener('offline', onAvailabilityChange);
    if (resume.current) {
      resume.current = false;
      void poll();
    } else if (!document.hidden && navigator.onLine) {
      timer = window.setTimeout(() => void poll(), INTERVAL_MS);
    }
    return () => {
      pause();
      document.removeEventListener('visibilitychange', onAvailabilityChange);
      window.removeEventListener('online', onAvailabilityChange);
      window.removeEventListener('offline', onAvailabilityChange);
    };
  }, [active, busy, panel, sync]);
}
