import { QueryClient, QueryClientProvider, useQuery } from '@tanstack/react-query';
import { act, render, waitFor } from '@testing-library/react';
import { createElement, createRef } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { blockApi } from '@core/blocks/block-api';
import { pageApi, type PageDetail, type PageTreeNode } from '@core/pages/page-api';
import { pageKeys } from '@core/query/notebook-cache';
import { computePrefetchPageIds, usePagePrefetch } from './use-page-prefetch';

function makeNode(index: number): PageTreeNode {
  return {
    id: `p-${index}`,
    parentId: null,
    title: `Page ${index}`,
    icon: null,
    slug: `page-${index}`,
    children: [],
  };
}

describe('computePrefetchPageIds', () => {
  const pages = Array.from({ length: 15 }, (_, i) => makeNode(i + 1));

  it('prefetches pages 1 and 2 when opening a notebook before activePageId resolves', () => {
    expect(computePrefetchPageIds(pages, null)).toEqual(['p-1', 'p-2']);
  });

  it('prefetches +1, -1, +2 in nearest-first serial order by default', () => {
    expect(computePrefetchPageIds(pages, 'p-8')).toEqual(['p-9', 'p-7', 'p-10']);
  });

  it('handles start-of-book boundary without out-of-range entries', () => {
    expect(computePrefetchPageIds(pages, 'p-1')).toEqual(['p-2', 'p-3']);
  });
});

describe('usePagePrefetch', () => {
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('waits 5 seconds before prefetching and aborts the in-flight request when editing starts', async () => {
    vi.useFakeTimers();
    const pages = [makeNode(1), makeNode(2), makeNode(3)];
    const accessCodeRef = createRef<string | null>();
    accessCodeRef.current = null;

    let capturedSignal: AbortSignal | undefined;
    const getSpy = vi.spyOn(pageApi, 'get').mockImplementation((_id, _code, signal) => {
      capturedSignal = signal;
      return new Promise(() => undefined);
    });
    vi.spyOn(blockApi, 'list').mockResolvedValue([]);

    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    function Harness({ isEditing }: { isEditing: boolean }) {
      usePagePrefetch({
        notebookId: 'nb-1',
        userId: 'u-1',
        accessCodeRef,
        codeEpoch: 0,
        orderedPages: pages,
        activePageId: 'p-1',
        isEditing,
      });
      return null;
    }

    const { rerender } = render(
      createElement(QueryClientProvider, { client }, createElement(Harness, { isEditing: false })),
    );

    await act(async () => {
      await vi.advanceTimersByTimeAsync(4900);
    });
    expect(getSpy).not.toHaveBeenCalled();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(200);
    });
    expect(getSpy).toHaveBeenCalledTimes(1);
    expect(capturedSignal?.aborted).toBe(false);

    rerender(
      createElement(QueryClientProvider, { client }, createElement(Harness, { isEditing: true })),
    );
    expect(capturedSignal?.aborted).toBe(true);
  });

  it('allows foreground navigation to a page currently being prefetched without AbortError', async () => {
    vi.useFakeTimers();
    const pages = [makeNode(1), makeNode(2)];
    const accessCodeRef = createRef<string | null>();
    accessCodeRef.current = null;

    const makeDetail = (id: string): PageDetail => ({
      id,
      notebookId: 'nb-1',
      parentId: null,
      title: `Title ${id}`,
      icon: null,
      slug: `page-${id}`,
      createdAtUtc: '2026-01-01T00:00:00Z',
      updatedAtUtc: '2026-01-01T00:00:00Z',
    });

    let callCount = 0;
    vi.spyOn(pageApi, 'get').mockImplementation((id, _code, signal) => {
      callCount += 1;
      if (id === 'p-2' && callCount === 2) {
        return new Promise<PageDetail>((_resolve, reject) => {
          signal?.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError')));
        });
      }
      return Promise.resolve(makeDetail(id));
    });
    vi.spyOn(blockApi, 'list').mockResolvedValue([]);

    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    let lastStatus = '';

    function ActivePage({ activePageId }: { activePageId: string }) {
      usePagePrefetch({
        notebookId: 'nb-1',
        userId: 'u-1',
        accessCodeRef,
        codeEpoch: 0,
        orderedPages: pages,
        activePageId,
        isEditing: false,
      });
      const q = useQuery({
        queryKey: pageKeys.detail('nb-1', activePageId, 'u-1', 0),
        queryFn: ({ signal }) => pageApi.get(activePageId, null, signal),
        retry: false,
      });
      lastStatus = q.status;
      return null;
    }

    const { rerender } = render(
      createElement(QueryClientProvider, { client }, createElement(ActivePage, { activePageId: 'p-1' })),
    );

    await act(async () => {
      await vi.advanceTimersByTimeAsync(5100);
    });
    expect(callCount).toBe(2);

    vi.useRealTimers();
    rerender(
      createElement(QueryClientProvider, { client }, createElement(ActivePage, { activePageId: 'p-2' })),
    );

    await waitFor(() => {
      expect(lastStatus).toBe('success');
    });
  });
});
