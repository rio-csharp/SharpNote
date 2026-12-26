import { renderHook, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { useAuthStore } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
import { HttpError } from '@core/http/http-error';
import { mediaApi } from './media-api';
import { accessCodeStorage } from '@core/notebooks/access-code-storage';
import { useAudioPlayerStore } from './audio-player-store';
import { acquireMediaUrl, resetMediaUrlCacheForTest, useMediaAccess } from './use-media-url';

const mediaPath = (id: number) =>
  `/api/media/11111111-1111-1111-1111-${String(id).padStart(12, '0')}`;
const mib = 1024 * 1024;

function mockMedia(size: number) {
  const fetch = vi.spyOn(mediaApi, 'fetchMediaBlob').mockResolvedValue({ size } as Blob);
  let count = 0;
  const create = vi.spyOn(URL, 'createObjectURL').mockImplementation(() => `blob:${++count}`);
  const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
  return { fetch, create, revoke };
}

async function loadAndRelease(id: number) {
  const media = acquireMediaUrl(mediaPath(id));
  const result = await media.result;
  media.release();
  return result.url;
}

describe('useMediaAccess', () => {
  afterEach(() => {
    useAudioPlayerStore.getState().stopAll();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    resetMediaUrlCacheForTest();
    sessionManager.resetForTest();
  });

  it('passes through external URLs directly without fetching', () => {
    const fetchSpy = vi.spyOn(mediaApi, 'fetchMediaBlob');
    const { result } = renderHook(() => useMediaAccess('https://example.com/a.png'));

    expect(result.current).toEqual({ url: 'https://example.com/a.png', restricted: false });
    expect(fetchSpy).not.toHaveBeenCalled();
  });

  it('reuses blob URLs within the same session and clears/revokes on session change', async () => {
    const mediaUrl = '/api/media/11111111-1111-1111-1111-111111111111';
    const blob = new Blob(['img'], { type: 'image/png' });
    const fetchSpy = vi.spyOn(mediaApi, 'fetchMediaBlob').mockResolvedValue(blob);
    const createSpy = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:mock-1');
    const revokeSpy = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);

    const first = renderHook(() => useMediaAccess(mediaUrl));
    await waitFor(() => expect(first.result.current.url).toBe('blob:mock-1'));
    expect(fetchSpy).toHaveBeenCalledTimes(1);

    const second = renderHook(() => useMediaAccess(mediaUrl));
    await waitFor(() => expect(second.result.current.url).toBe('blob:mock-1'));
    expect(fetchSpy).toHaveBeenCalledTimes(1);
    expect(createSpy).toHaveBeenCalledTimes(1);

    fetchSpy.mockRejectedValueOnce(new HttpError(404, 'Not Found', mediaUrl, null));
    sessionManager.resetForTest();
    useAuthStore.setState({ sessionId: 'new-session' });

    await waitFor(() => expect(revokeSpy).toHaveBeenCalledWith('blob:mock-1'));
    await waitFor(() => expect(first.result.current.restricted).toBe(true));
    expect(first.result.current.url).toBe('');
  });

  it('deduplicates in-flight requests and releases oversized media only after the last unmount', async () => {
    const { fetch, create, revoke } = mockMedia(8 * mib + 1);
    const first = renderHook(() => useMediaAccess(mediaPath(1)));
    const second = renderHook(() => useMediaAccess(mediaPath(1)));
    await waitFor(() => expect(second.result.current.url).toBe('blob:1'));
    expect(fetch).toHaveBeenCalledOnce();
    expect(create).toHaveBeenCalledOnce();
    first.unmount();
    expect(revoke).not.toHaveBeenCalled();
    second.unmount();
    expect(revoke).toHaveBeenCalledExactlyOnceWith('blob:1');
    expect(await loadAndRelease(1)).toBe('blob:2');
  });

  it('keeps 64 MiB of recently used objects and protects active references beyond the budget', async () => {
    const { revoke } = mockMedia(8 * mib);
    const active = Array.from({ length: 9 }, (_, i) => acquireMediaUrl(mediaPath(i)));
    await Promise.all(active.map((item) => item.result));
    expect(revoke).not.toHaveBeenCalled();
    active[2]!.release();
    expect(revoke).toHaveBeenCalledExactlyOnceWith('blob:3');
    active.forEach((item) => item.release());
    expect(await loadAndRelease(0)).toBe('blob:1');
    await loadAndRelease(9);
    expect(revoke).toHaveBeenCalledTimes(2);
    expect(revoke).toHaveBeenLastCalledWith('blob:2');
  });

  it('does not return a revoked URL when switching away and back before a refetch completes', async () => {
    const { revoke } = mockMedia(9 * mib);
    const hook = renderHook((path: string) => useMediaAccess(path), { initialProps: mediaPath(1) });
    await waitFor(() => expect(hook.result.current.url).toBe('blob:1'));
    hook.rerender('https://example.com/other.png');
    expect(revoke).toHaveBeenCalledWith('blob:1');
    hook.rerender(mediaPath(1));
    expect(hook.result.current.url).toBe('');
    await waitFor(() => expect(hook.result.current.url).toBe('blob:2'));
  });

  it('does not create object URLs for abandoned or stale requests', async () => {
    const { create } = mockMedia(20);
    const abandoned = acquireMediaUrl(mediaPath(1));
    abandoned.release();
    expect((await abandoned.result).url).toBe('');
    const stale = acquireMediaUrl(mediaPath(2));
    sessionManager.resetForTest();
    expect((await stale.result).url).toBe('');
    expect(create).not.toHaveBeenCalled();
  });

  it('rechecks media after an access code revision', async () => {
    const { fetch } = mockMedia(10);
    const first = acquireMediaUrl(mediaPath(1), 'first');
    await first.result;
    first.release();
    accessCodeStorage.clear('test', 'book');
    fetch.mockRejectedValueOnce(new HttpError(403, 'Forbidden', mediaPath(1), null));
    const second = acquireMediaUrl(mediaPath(1), 'second');
    expect(await second.result).toEqual({ url: '', restricted: true });
    expect(fetch).toHaveBeenCalledTimes(2);
    second.release();
  });

  it('keeps inline playback alive past the count limit and releases it on end', async () => {
    const { revoke, fetch } = mockMedia(32);
    fetch.mockResolvedValueOnce({ size: 9 * mib } as Blob);
    const play = vi.fn().mockResolvedValue(undefined);
    let audio!: HTMLAudioElement;
    vi.stubGlobal(
      'Audio',
      class {
        constructor() {
          audio = Object.assign(document.createElement('audio'), {
            play,
            pause: vi.fn(),
            load: vi.fn(),
          });
          return audio;
        }
      },
    );
    useAudioPlayerStore.getState().toggleInline('clip', mediaPath(0));
    await waitFor(() => expect(play).toHaveBeenCalledOnce());
    for (let i = 1; i <= 200; i++) await loadAndRelease(i);
    expect(revoke).toHaveBeenCalledExactlyOnceWith('blob:2');
    audio.dispatchEvent(new Event('ended'));
    expect(revoke).toHaveBeenLastCalledWith('blob:1');
    expect(useAudioPlayerStore.getState().activeId).toBeNull();
  });

  it('distinguishes transient server errors from access denial', async () => {
    const mediaUrl = '/api/media/22222222-2222-2222-2222-222222222222';
    vi.spyOn(mediaApi, 'fetchMediaBlob').mockRejectedValueOnce(
      new HttpError(503, 'Service Unavailable', mediaUrl, null),
    );

    const { result } = renderHook(() => useMediaAccess(mediaUrl));
    await waitFor(() => expect(result.current.failed).toBe(true));
    expect(result.current.restricted).toBe(false);
    expect(result.current.url).toBe('');
  });
});
