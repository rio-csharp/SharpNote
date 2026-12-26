import { QueryClient } from '@tanstack/react-query';
import { describe, expect, it } from 'vitest';
import { invalidateAiWorkspaceMutated, invalidatePageContentUpdated } from './notebook-cache';

describe('notebook-cache', () => {
  it('invalidates page metadata and both notebook and global search without invalidating blocks', () => {
    const client = new QueryClient();
    const treeKey = ['pages', 'nb-1', 'tree', 'u-1', 0] as const;
    const pageKey = ['pages', 'nb-1', 'by-id', 'p-1', 'u-1', 0] as const;
    const blocksKey = ['pages', 'nb-1', 'blocks', 'p-1', 0] as const;
    const notebookSearchKey = ['notes-search', 'nb-1', 0, false, 'hello'] as const;
    const globalSearchKey = ['notes-search', null, 0, false, 'hello'] as const;

    client.setQueryData(treeKey, []);
    client.setQueryData(pageKey, { id: 'p-1' });
    client.setQueryData(blocksKey, []);
    client.setQueryData(notebookSearchKey, { items: [] });
    client.setQueryData(globalSearchKey, { items: [] });

    invalidatePageContentUpdated(client, 'nb-1', 'p-1');

    expect(client.getQueryState(treeKey)?.isInvalidated).toBe(true);
    expect(client.getQueryState(pageKey)?.isInvalidated).toBe(true);
    expect(client.getQueryState(blocksKey)?.isInvalidated).toBe(false);
    expect(client.getQueryState(notebookSearchKey)?.isInvalidated).toBe(true);
    expect(client.getQueryState(globalSearchKey)?.isInvalidated).toBe(true);
  });

  it('invalidates notebook blocks, trash, and notebook queries on AI workspace mutation', () => {
    const client = new QueryClient();
    const notebookKey = ['notebook-by-url', 'u-1', true, 'rio', 'notes'] as const;
    const blocksKey = ['pages', 'nb-1', 'blocks', 'p-1', 0] as const;
    const otherBlocksKey = ['pages', 'nb-1', 'blocks', 'p-2', 0] as const;
    const trashKey = ['pages', 'nb-1', 'trash', 1] as const;
    const globalSearchKey = ['notes-search', null, 0, false, 'hello'] as const;

    client.setQueryData(notebookKey, { id: 'nb-1' });
    client.setQueryData(blocksKey, []);
    client.setQueryData(otherBlocksKey, []);
    client.setQueryData(trashKey, { items: [] });
    client.setQueryData(globalSearchKey, { items: [] });

    invalidateAiWorkspaceMutated(client, 'nb-1', notebookKey);

    expect(client.getQueryState(notebookKey)?.isInvalidated).toBe(true);
    expect(client.getQueryState(blocksKey)?.isInvalidated).toBe(true);
    expect(client.getQueryState(otherBlocksKey)?.isInvalidated).toBe(true);
    expect(client.getQueryState(trashKey)?.isInvalidated).toBe(true);
    expect(client.getQueryState(globalSearchKey)?.isInvalidated).toBe(true);
  });
});
