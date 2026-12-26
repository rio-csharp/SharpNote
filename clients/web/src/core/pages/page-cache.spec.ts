import 'fake-indexeddb/auto';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { BlockResponse } from '@core/blocks/block-api';
import type { PageDetail } from './page-api';
import {
  clearNotebookPageCache,
  clearUserPageCache,
  deleteCachedPage,
  getCachedPage,
  PAGE_CACHE_MAX_ENTRY_BYTES,
  PAGE_CACHE_TTL_MS,
  putCachedPage,
} from './page-cache';

function makePage(id: string, notebookId = 'nb-1'): PageDetail {
  return {
    id,
    notebookId,
    parentId: null,
    title: `Page ${id}`,
    icon: null,
    slug: `page-${id}`,
    createdAtUtc: '2026-01-01T00:00:00Z',
    updatedAtUtc: '2026-01-01T00:00:00Z',
  };
}

const sampleBlocks: BlockResponse[] = [
  {
    id: 'b-1',
    parentBlockId: null,
    type: 'paragraph',
    content: { spans: [{ text: 'Hello' }] },
    version: 1,
  },
];

describe('page-cache', () => {
  afterEach(async () => {
    vi.restoreAllMocks();
    await clearUserPageCache('u-1');
    await clearUserPageCache('u-2');
    await clearUserPageCache(null);
  });

  it('isolates cached pages by user and notebook and clears on delete/logout/notebook clear', async () => {
    await putCachedPage('u-1', 'nb-1', makePage('p-1', 'nb-1'), sampleBlocks);
    await putCachedPage('u-1', 'nb-2', makePage('p-2', 'nb-2'), sampleBlocks);
    await putCachedPage('u-2', 'nb-1', makePage('p-1', 'nb-1'), sampleBlocks);

    expect((await getCachedPage('u-1', 'nb-1', 'p-1'))?.page.id).toBe('p-1');
    expect((await getCachedPage('u-2', 'nb-1', 'p-1'))?.page.id).toBe('p-1');

    await clearNotebookPageCache('nb-1');
    expect(await getCachedPage('u-1', 'nb-1', 'p-1')).toBeNull();
    expect(await getCachedPage('u-2', 'nb-1', 'p-1')).toBeNull();
    expect((await getCachedPage('u-1', 'nb-2', 'p-2'))?.page.id).toBe('p-2');

    await clearUserPageCache('u-1');
    expect(await getCachedPage('u-1', 'nb-2', 'p-2')).toBeNull();
  });

  it('evicts least recently accessed entries when exceeding maxEntries', async () => {
    let now = 1_000_000;
    vi.spyOn(Date, 'now').mockImplementation(() => now);

    await putCachedPage('u-1', 'nb-1', makePage('p-1'), sampleBlocks, 2);
    now += 100;
    await putCachedPage('u-1', 'nb-1', makePage('p-2'), sampleBlocks, 2);
    now += 100;
    // Touch p-1 so p-2 becomes least recently used
    expect((await getCachedPage('u-1', 'nb-1', 'p-1', 0))?.page.id).toBe('p-1');
    now += 100;
    await putCachedPage('u-1', 'nb-1', makePage('p-3'), sampleBlocks, 2);

    expect(await getCachedPage('u-1', 'nb-1', 'p-2')).toBeNull();
    expect((await getCachedPage('u-1', 'nb-1', 'p-1'))?.page.id).toBe('p-1');
    expect((await getCachedPage('u-1', 'nb-1', 'p-3'))?.page.id).toBe('p-3');

    await deleteCachedPage('u-1', 'nb-1', 'p-1');
    expect(await getCachedPage('u-1', 'nb-1', 'p-1')).toBeNull();
  });

  it('budgets UTF-8 payload bytes, replacing entries without double counting or reading all pages', async () => {
    const blocks: BlockResponse[] = [
      { ...sampleBlocks[0]!, content: { spans: [{ text: '页面内容'.repeat(200) }] } },
    ];
    const size = new TextEncoder().encode(JSON.stringify({ page: makePage('p-1'), blocks })).length;
    let now = 123000;
    vi.spyOn(Date, 'now').mockImplementation(() => ++now);
    const getAll = vi.spyOn(IDBObjectStore.prototype, 'getAll');
    const save = (id: string) => putCachedPage('u-1', 'nb-1', makePage(id), blocks, 100, 2 * size);
    await save('p-1');
    await save('p-2');
    await save('p-1');
    expect((await getCachedPage('u-1', 'nb-1', 'p-2'))?.blocks).toEqual(blocks);
    await save('p-3');
    expect(await getCachedPage('u-1', 'nb-1', 'p-2')).toBeNull();
    expect((await getCachedPage('u-1', 'nb-1', 'p-1'))?.blocks).toEqual(blocks);
    expect((await getCachedPage('u-1', 'nb-1', 'p-3'))?.blocks).toEqual(blocks);
    expect(getAll).not.toHaveBeenCalled();
  });

  it('drops a stale copy when a page grows beyond 2 MiB without evicting other pages', async () => {
    await putCachedPage('u-1', 'nb-1', makePage('p-1'), sampleBlocks);
    await putCachedPage('u-1', 'nb-1', makePage('p-2'), sampleBlocks);
    const bigText = '文'.repeat(Math.ceil(PAGE_CACHE_MAX_ENTRY_BYTES / 3));
    await putCachedPage('u-1', 'nb-1', makePage('p-1'), [
      { ...sampleBlocks[0]!, content: { spans: [{ text: bigText }] } },
    ]);
    expect(await getCachedPage('u-1', 'nb-1', 'p-1')).toBeNull();
    expect((await getCachedPage('u-1', 'nb-1', 'p-2'))?.blocks).toEqual(sampleBlocks);
  });

  it('keeps page metadata and content consistent during concurrent writes and LRU touches', async () => {
    let now = 10000;
    vi.spyOn(Date, 'now').mockImplementation(() => ++now);
    const size = new TextEncoder().encode(
      JSON.stringify({ page: makePage('p-1'), blocks: sampleBlocks }),
    ).length;
    const save = (id: string) =>
      putCachedPage('u-1', 'nb-1', makePage(id), sampleBlocks, 100, size * 2);
    await Promise.all(['p-1', 'p-2', 'p-3'].map(save));
    expect(await getCachedPage('u-1', 'nb-1', 'p-1')).toBeNull();
    const put = vi.spyOn(IDBObjectStore.prototype, 'put');
    expect((await getCachedPage('u-1', 'nb-1', 'p-2', 0))?.blocks).toEqual(sampleBlocks);
    expect(put).toHaveBeenCalledOnce();
    expect(put.mock.calls[0]![0]).not.toHaveProperty('blocks');
    await save('p-4');
    expect(await getCachedPage('u-1', 'nb-1', 'p-3')).toBeNull();
    expect((await getCachedPage('u-1', 'nb-1', 'p-2'))?.blocks).toEqual(sampleBlocks);
  });

  it('expires cached entries after TTL', async () => {
    let now = 2_000_000;
    vi.spyOn(Date, 'now').mockImplementation(() => now);

    await putCachedPage('u-1', 'nb-1', makePage('p-ttl'), sampleBlocks);
    now += PAGE_CACHE_TTL_MS + 1;
    expect(await getCachedPage('u-1', 'nb-1', 'p-ttl')).toBeNull();
  });
});
