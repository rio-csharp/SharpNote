import { useEffect, useMemo, useState } from 'react';
import {
  findActiveCueIndex,
  parseSubtitles,
  type SubtitleCue,
} from '@core/media/subtitle-parser';

export function useSubtitles(resolvedSubtitleUrl: string, currentTime: number) {
  const [subtitleState, setSubtitleState] = useState<{
    url: string;
    cues: SubtitleCue[];
    error: boolean;
  }>({ url: '', cues: [], error: false });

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

  const cues = useMemo(
    () => (subtitleState.url === resolvedSubtitleUrl ? subtitleState.cues : []),
    [subtitleState, resolvedSubtitleUrl],
  );
  const subtitleError = subtitleState.url === resolvedSubtitleUrl && subtitleState.error;

  const activeCueIndex = useMemo(() => findActiveCueIndex(cues, currentTime), [cues, currentTime]);
  const activeCue = activeCueIndex >= 0 ? cues[activeCueIndex] : null;

  return {
    cues,
    subtitleError,
    activeCueIndex,
    activeCue,
  };
}
