import 'fake-indexeddb/auto';
import { afterEach, expect, it, vi } from 'vitest';
import * as pages from '@core/pages/page-cache';
import { clearUserDrafts, deleteDraft, DRAFT_TTL_MS, getDraft, putDraft } from './draft-storage';

afterEach(() => vi.restoreAllMocks());

it('keeps drafts separate across pages and users and expires them after 24 hours', async () => {
  const draft = { userId: 'u', pageId: 'a', content: '{}', baseline: '[]', updatedAt: Date.now() };
  await putDraft(draft);
  await putDraft({ ...draft, pageId: 'b', updatedAt: Date.now() - DRAFT_TTL_MS });
  await putDraft({ ...draft, userId: 'v' });
  expect(await getDraft('u', 'a')).toEqual(draft);
  expect(await getDraft('u', 'b')).toBeNull();
  await clearUserDrafts('u');
  expect(await getDraft('u', 'a')).toBeNull();
  expect(await getDraft('v', 'a')).toMatchObject({ userId: 'v' });
});

const draft = {
  userId: 'writer',
  pageId: 'page',
  content: 'latest',
  baseline: '[]',
  updatedAt: Date.now(),
};

function failWrite(name = 'QuotaExceededError') {
  return vi.spyOn(IDBObjectStore.prototype, 'put').mockImplementationOnce(() => {
    throw new DOMException('Write failed', name);
  });
}

it('only clears the page cache on quota failure and retries the same draft once', async () => {
  const other = { ...draft, pageId: 'other' };
  await putDraft(other);
  const clear = vi.spyOn(pages, 'clearAllPageCache');
  const put = failWrite();
  await putDraft(draft);
  expect(clear).toHaveBeenCalledOnce();
  expect(put).toHaveBeenCalledTimes(2);
  expect(await getDraft('writer', 'page')).toEqual(draft);
  expect(await getDraft('writer', 'other')).toEqual(other);
});

it('surfaces a second quota error and keeps the previous draft', async () => {
  await putDraft({ ...draft, content: 'previous' });
  const clear = vi.spyOn(pages, 'clearAllPageCache');
  const put = failWrite().mockImplementationOnce(() => {
    throw new DOMException('Still full', 'QuotaExceededError');
  });
  await expect(putDraft(draft)).rejects.toThrow('Still full');
  expect(put).toHaveBeenCalledTimes(2);
  expect(clear).toHaveBeenCalledOnce();
  expect((await getDraft('writer', 'page'))?.content).toBe('previous');
});

it('does not clear page data on unrelated write failures', async () => {
  const clear = vi.spyOn(pages, 'clearAllPageCache');
  const put = failWrite('DataCloneError');
  await expect(putDraft(draft)).rejects.toMatchObject({ name: 'DataCloneError' });
  expect(put).toHaveBeenCalledOnce();
  expect(clear).not.toHaveBeenCalled();
});

it.each(['replace', 'delete', 'logout', 'session change'])(
  'cancels a stale draft retry after %s during cache cleanup',
  async (action) => {
    await deleteDraft('writer', 'page');
    let current = true;
    vi.spyOn(pages, 'clearAllPageCache').mockImplementationOnce(async () => {
      if (action === 'replace') await putDraft({ ...draft, content: 'newer' });
      if (action === 'delete') await deleteDraft('writer', 'page');
      if (action === 'logout') await clearUserDrafts('writer');
      if (action === 'session change') current = false;
    });
    const put = failWrite();
    await putDraft(draft, () => current);
    expect(put).toHaveBeenCalledTimes(action === 'replace' ? 2 : 1);
    const saved = await getDraft('writer', 'page');
    expect(saved?.content).toBe(action === 'replace' ? 'newer' : undefined);
  },
);
