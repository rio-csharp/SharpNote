import 'fake-indexeddb/auto';
import { expect, it } from 'vitest';
import { clearUserDrafts, DRAFT_TTL_MS, getDraft, putDraft } from './draft-storage';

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
