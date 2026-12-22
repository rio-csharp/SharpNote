import { renderHook, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { useAuthStore } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
import { HttpError } from '@core/http/http-error';
import { mediaApi } from './media-api';
import { resetMediaUrlCacheForTest, useMediaAccess } from './use-media-url';

describe('useMediaAccess', () => {
  afterEach(() => {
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
