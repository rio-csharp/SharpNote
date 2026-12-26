import type { BlockResponse } from '@core/blocks/block-api';
import type { PageDetail } from './page-api';

const DB_NAME = 'sharpnote-page-cache';
const STORE_NAME = 'pages';
const METADATA = 'metadata';
const INDEX_ACCESSED_AT = 'byAccessedAt';
const INDEX_USER_ID = 'byUserId';
const INDEX_NOTEBOOK_ID = 'byNotebookId';

export const PAGE_CACHE_TTL_MS = 7 * 24 * 60 * 60 * 1000;
export const PAGE_CACHE_MAX_ENTRIES = 100;
export const PAGE_CACHE_MAX_BYTES = 32 * 1024 * 1024;
export const PAGE_CACHE_MAX_ENTRY_BYTES = 2 * 1024 * 1024;
export const PAGE_CACHE_TOUCH_INTERVAL_MS = 5 * 60 * 1000;

interface PageMetadata {
  bytes: number;
  key: string;
  userId: string;
  notebookId: string;
  pageId: string;
  cachedAt: number;
  accessedAt: number;
}

interface PageContent {
  page: PageDetail;
  blocks: BlockResponse[];
}

export type CachedPageEntry = Omit<PageMetadata, 'bytes'> & PageContent;

function normalizeUserId(userId: string | null | undefined): string {
  return userId && userId.length > 0 ? userId : 'anon';
}

export function pageCacheKey(
  userId: string | null | undefined,
  notebookId: string,
  pageId: string,
): string {
  return `${normalizeUserId(userId)}:${notebookId}:${pageId}`;
}

let connection: Promise<IDBDatabase> | undefined;

function hasIndexedDb(): boolean {
  return typeof indexedDB !== 'undefined';
}

function openDb(): Promise<IDBDatabase> {
  if (!hasIndexedDb()) {
    return Promise.reject(new Error('IndexedDB is not available'));
  }
  connection ??= new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open(DB_NAME, 2);
    request.onupgradeneeded = () => {
      const db = request.result;
      // Version 1 stored whole pages without byte counts. Only the disposable cache is rebuilt.
      if (db.objectStoreNames.contains(STORE_NAME)) db.deleteObjectStore(STORE_NAME);
      db.createObjectStore(STORE_NAME);
      const metadata = db.createObjectStore(METADATA, { keyPath: 'key' });
      metadata.createIndex(INDEX_ACCESSED_AT, 'accessedAt');
      metadata.createIndex(INDEX_USER_ID, 'userId');
      metadata.createIndex(INDEX_NOTEBOOK_ID, 'notebookId');
    };
    request.onsuccess = () => {
      const db = request.result;
      db.onversionchange = db.onclose = () => {
        db.close();
        connection = undefined;
      };
      resolve(db);
    };
    request.onerror = () => reject(request.error ?? new Error('Cannot open page cache'));
  }).catch((error) => {
    connection = undefined;
    throw error;
  });
  return connection;
}

async function transact(
  run: (metadata: IDBObjectStore, pages: IDBObjectStore) => void,
): Promise<void> {
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const transaction = db.transaction([METADATA, STORE_NAME], 'readwrite');
    transaction.oncomplete = () => resolve();
    transaction.onabort = () =>
      reject(transaction.error ?? new Error('Page cache transaction aborted'));
    try {
      run(transaction.objectStore(METADATA), transaction.objectStore(STORE_NAME));
    } catch (error) {
      transaction.abort();
      reject(error instanceof Error ? error : new Error('Page cache transaction failed'));
    }
  });
}

function remove(metadata: IDBObjectStore, pages: IDBObjectStore, key: string) {
  metadata.delete(key);
  pages.delete(key);
}

function parseContent(value: unknown, notebookId: string, pageId: string): PageContent | null {
  if (typeof value !== 'string') return null;
  try {
    const { page, blocks } = JSON.parse(value) as PageContent;
    if (page.id === pageId && page.notebookId === notebookId && Array.isArray(blocks)) {
      return { page, blocks };
    }
  } catch {
    return null;
  }
  return null;
}

export async function getCachedPage(
  userId: string | null | undefined,
  notebookId: string,
  pageId: string,
  touchIntervalMs = PAGE_CACHE_TOUCH_INTERVAL_MS,
): Promise<CachedPageEntry | null> {
  if (!hasIndexedDb()) return null;
  const key = pageCacheKey(userId, notebookId, pageId);
  const expectedUser = normalizeUserId(userId);
  let result: CachedPageEntry | null = null;
  try {
    await transact((metadata, pages) => {
      const request = metadata.get(key);
      request.onsuccess = () => {
        const entry = request.result as PageMetadata | undefined;
        if (!entry) return;
        if (
          entry.userId !== expectedUser ||
          entry.notebookId !== notebookId ||
          entry.pageId !== pageId
        ) {
          return;
        }
        const now = Date.now();
        if (!Number.isFinite(entry.cachedAt) || now - entry.cachedAt >= PAGE_CACHE_TTL_MS) {
          remove(metadata, pages, key);
          return;
        }
        const content = pages.get(key);
        content.onsuccess = () => {
          const parsed = parseContent(content.result, notebookId, pageId);
          if (!parsed) {
            remove(metadata, pages, key);
            return;
          }
          if (now - entry.accessedAt >= touchIntervalMs) {
            entry.accessedAt = now;
            metadata.put(entry);
          }
          result = {
            key,
            userId: expectedUser,
            notebookId,
            pageId,
            ...parsed,
            cachedAt: entry.cachedAt,
            accessedAt: entry.accessedAt,
          };
        };
      };
    });
  } catch {
    return null;
  }
  return result;
}

export async function putCachedPage(
  userId: string | null | undefined,
  notebookId: string,
  page: PageDetail,
  blocks: BlockResponse[],
  maxEntries = PAGE_CACHE_MAX_ENTRIES,
  maxBytes = PAGE_CACHE_MAX_BYTES,
): Promise<void> {
  if (!hasIndexedDb()) return;
  const normalizedUser = normalizeUserId(userId);
  const key = pageCacheKey(normalizedUser, notebookId, page.id);
  try {
    const content = JSON.stringify({ page, blocks });
    const limit = Math.min(maxBytes, PAGE_CACHE_MAX_ENTRY_BYTES);
    const bytes =
      content.length > limit ? content.length : new TextEncoder().encode(content).length;
    if (bytes > limit || maxEntries < 1) return deleteCachedPage(userId, notebookId, page.id);

    const now = Date.now();
    const entry: PageMetadata = {
      key,
      userId: normalizedUser,
      notebookId,
      pageId: page.id,
      bytes,
      cachedAt: now,
      accessedAt: now,
    };
    await transact((metadata, pages) => {
      const request = metadata.index(INDEX_ACCESSED_AT).getAll();
      request.onsuccess = () => {
        const others = (request.result as PageMetadata[]).filter((item) => item.key !== key);
        let total = others.reduce((sum, item) => sum + item.bytes, bytes);
        let count = others.length + 1;
        for (const item of others) {
          if (count <= maxEntries && total <= maxBytes) break;
          remove(metadata, pages, item.key);
          total -= item.bytes;
          count--;
        }
        metadata.put(entry);
        pages.put(content, key);
      };
    });
  } catch {
    // Best-effort cache write
  }
}

export async function deleteCachedPage(
  userId: string | null | undefined,
  notebookId: string,
  pageId: string,
): Promise<void> {
  if (!hasIndexedDb()) return;
  try {
    await transact((metadata, pages) => {
      remove(metadata, pages, pageCacheKey(userId, notebookId, pageId));
    });
  } catch {
    // Best-effort cache cleanup
  }
}

async function clearMatchingPages(index: string, value: string): Promise<void> {
  if (!hasIndexedDb()) return;
  try {
    await transact((metadata, pages) => {
      const request = metadata.index(index).getAllKeys(value);
      request.onsuccess = () => {
        for (const key of request.result) remove(metadata, pages, key as string);
      };
    });
  } catch {
    // Best-effort cache cleanup
  }
}

export function clearNotebookPageCache(notebookId: string): Promise<void> {
  return clearMatchingPages(INDEX_NOTEBOOK_ID, notebookId);
}

export function clearUserPageCache(userId: string | null | undefined): Promise<void> {
  return clearMatchingPages(INDEX_USER_ID, normalizeUserId(userId));
}

export async function clearAllPageCache(): Promise<void> {
  if (!hasIndexedDb()) return;
  try {
    await transact((metadata, pages) => {
      metadata.clear();
      pages.clear();
    });
  } catch {
    // Best-effort cache cleanup
  }
}
