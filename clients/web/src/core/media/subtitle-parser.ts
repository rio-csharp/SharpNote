export interface SubtitleCue {
  id: string;
  start: number;
  end: number;
  text: string;
}

const TIMESTAMP_LINE =
  /^(\d{1,2}:)?\d{2}:\d{2}[.,]\d{3}\s*-->\s*(\d{1,2}:)?\d{2}:\d{2}[.,]\d{3}/;

function parseTimestamp(raw: string): number {
  const normalized = raw.trim().replace(',', '.');
  const parts = normalized.split(':');
  if (parts.length === 3) {
    const hours = Number(parts[0]);
    const minutes = Number(parts[1]);
    const seconds = Number(parts[2]);
    return hours * 3600 + minutes * 60 + seconds;
  }
  if (parts.length === 2) {
    const minutes = Number(parts[0]);
    const seconds = Number(parts[1]);
    return minutes * 60 + seconds;
  }
  return 0;
}

function stripTags(text: string): string {
  return text.replace(/<[^>]+>/g, '').trim();
}

export function parseSubtitles(raw: string): SubtitleCue[] {
  const normalized = raw.replace(/^\uFEFF/, '').replace(/\r\n/g, '\n').replace(/\r/g, '\n');
  const blocks = normalized.split(/\n{2,}/);
  const cues: SubtitleCue[] = [];

  for (const block of blocks) {
    const lines = block
      .split('\n')
      .map((line) => line.trim())
      .filter((line) => line.length > 0);

    if (lines.length === 0) {
      continue;
    }

    if (lines[0]?.startsWith('WEBVTT') || lines[0]?.startsWith('NOTE') || lines[0]?.startsWith('STYLE')) {
      continue;
    }

    const timeLineIndex = lines.findIndex((line) => TIMESTAMP_LINE.test(line));
    if (timeLineIndex < 0) {
      continue;
    }

    const timeLine = lines[timeLineIndex]!;
    const arrowIndex = timeLine.indexOf('-->');
    const startRaw = timeLine.slice(0, arrowIndex).trim();
    const endRaw = timeLine
      .slice(arrowIndex + 3)
      .trim()
      .split(/\s+/)[0]!;

    const start = parseTimestamp(startRaw);
    const end = parseTimestamp(endRaw);
    const text = stripTags(lines.slice(timeLineIndex + 1).join('\n'));

    if (!Number.isFinite(start) || !Number.isFinite(end) || text.length === 0) {
      continue;
    }

    cues.push({
      id: `cue-${cues.length}`,
      start,
      end,
      text,
    });
  }

  return cues;
}

export function findActiveCueIndex(cues: readonly SubtitleCue[], currentTime: number): number {
  for (let i = 0; i < cues.length; i += 1) {
    const cue = cues[i]!;
    if (currentTime >= cue.start && currentTime <= cue.end) {
      return i;
    }
  }
  return -1;
}

export function formatTimestamp(seconds: number): string {
  if (!Number.isFinite(seconds) || seconds < 0) {
    return '00:00';
  }
  const total = Math.floor(seconds);
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const secs = total % 60;
  const mm = String(minutes).padStart(2, '0');
  const ss = String(secs).padStart(2, '0');
  return hours > 0 ? `${hours}:${mm}:${ss}` : `${mm}:${ss}`;
}
