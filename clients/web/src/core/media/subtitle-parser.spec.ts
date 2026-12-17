import { describe, expect, it } from 'vitest';
import { findActiveCueIndex, formatTimestamp, parseSubtitles } from './subtitle-parser';

describe('subtitle-parser', () => {
  it('parses SRT subtitles', () => {
    const srt = `1
00:00:01,500 --> 00:00:04,000
Hello world!

2
00:00:05,000 --> 00:00:08,250
Second line
with wrap`;

    const cues = parseSubtitles(srt);
    expect(cues).toHaveLength(2);
    expect(cues[0]).toMatchObject({ start: 1.5, end: 4, text: 'Hello world!' });
    expect(cues[1]).toMatchObject({ start: 5, end: 8.25, text: 'Second line\nwith wrap' });
  });

  it('parses WebVTT subtitles and finds active cue', () => {
    const vtt = `WEBVTT

00:02.000 --> 00:05.500
<i>Ephemeral</i> means short-lived.

00:06.000 --> 00:10.000
Click to seek.`;

    const cues = parseSubtitles(vtt);
    expect(cues).toHaveLength(2);
    expect(cues[0]?.text).toBe('Ephemeral means short-lived.');
    expect(findActiveCueIndex(cues, 3.2)).toBe(0);
    expect(findActiveCueIndex(cues, 5.8)).toBe(-1);
    expect(findActiveCueIndex(cues, 7)).toBe(1);
    expect(formatTimestamp(65)).toBe('01:05');
    expect(formatTimestamp(3661)).toBe('1:01:01');
  });
});
