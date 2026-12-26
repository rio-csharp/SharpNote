import type { BlockResponse } from '@core/blocks/block-api';
import type { PageDetail } from './page-api';

const DB_NAME = 'sharpnote-page-cache';
const STORE_NAME = 'pages';
const INDEX_ACCESSED_AT = 'byAccessedAt';
const INDEX_USER_ID = 'byUserId';
const INDEX_NOTEBOOK_ID = 'byNotebookId';

export const PAGE_CACHE_TTL_MS = 7 * 24 * 60 * 60 * 1000;
export const PAGE_CACHE_MAX_ENTRIES = 100;
export const PAGE_CACHE_TOUCH_INTERVAL_MS = 5 * 60 * 1000;

export interface CachedPageEntry {
  key: string;
  userId: string;
  notebookId: string;
  pageId: string;
  page: PageDetail;
  blocks: BlockResponse[];
  cachedAt: number;
  accessedAt: number;
}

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
    const request = indexedDB.open(DB_NAME, 1);
    request.onupgradeneeded = () => {
      const db = request.result;
      if (!db.objectStoreNames.contains(STORE_NAME)) {
        const store = db.createObjectStore(STORE_NAME, { keyPath: 'key' });
        store.createIndex(INDEX_ACCESSED_AT, 'accessedAt', { unique: false });
        store.createIndex(INDEX_USER_ID, 'userId', { unique: false });
        store.createIndex(INDEX_NOTEBOOK_ID, 'notebookId', { unique: false });
      }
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
  mode: IDBTransactionMode,
  run: (store: IDBObjectStore) => void,
): Promise<void> {
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const transaction = db.transaction(STORE_NAME, mode);
    transaction.oncomplete = () => resolve();
    transaction.onabort = () =>
      reject(transaction.error ?? new Error('Page cache transaction aborted'));
    transaction.onerror = () =>
      reject(transaction.error ?? new Error('Page cache transaction failed'));
    run(transaction.objectStore(STORE_NAME));
  });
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
    await transact('readwrite', (store) => {
      const request = store.get(key);
      request.onsuccess = () => {
        const entry = request.result as CachedPageEntry | undefined;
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
          store.delete(key);
          return;
        }
        if (now - entry.accessedAt >= touchIntervalMs) {
          const touched: CachedPageEntry = { ...entry, accessedAt: now };
          store.put(touched);
          result = touched;
        } else {
          result = entry;
        }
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
): Promise<void> {
  if (!hasIndexedDb()) return;
  const now = Date.now();
  const normalizedUser = normalizeUserId(userId);
  const entry: CachedPageEntry = {
    key: pageCacheKey(normalizedUser, notebookId, page.id),
    userId: normalizedUser,
    notebookId,
    pageId: page.id,
    page,
    blocks,
    cachedAt: now,
    accessedAt: now,
  };

  try {
    await transact('readwrite', (store) => {
      store.put(entry);
      const countReq = store.count();
      countReq.onsuccess = () => {
        const excess = countReq.result - maxEntries;
        if (excess <= 0) return;
        let removed = 0;
        const cursorReq = store.index(INDEX_ACCESSED_AT).openCursor();
        cursorReq.onsuccess = () => {
          const cursor = cursorReq.result;
          if (!cursor || removed >= excess) return;
          cursor.delete();
          removed += 1;
          cursor.continue();
        };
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
    await transact('readwrite', (store) => {
      store.delete(pageCacheKey(userId, notebookId, pageId));
    });
  } catch {
    // Best-effort cache cleanup
  }
}

export async function clearNotebookPageCache(notebookId: string): Promise<void> {
  if (!hasIndexedDb()) return;
  try {
    await transact('readwrite', (store) => {
      const cursorReq = store.index(INDEX_NOTEBOOK_ID).openCursor(IDBKeyRange.only(notebookId));
      cursorReq.onsuccess = () => {
        const cursor = cursorReq.result;
        if (!cursor) return;
        cursor.delete();
        cursor.continue();
      };
    });
  } catch {
    // Best-effort cache cleanup
  }
}

export async function clearUserPageCache(userId: string | null | undefined): Promise<void> {
  if (!hasIndexedDb()) return;
  const targetUser = normalizeUserId(userId);
  try {
    await transact('readwrite', (store) => {
      const cursorReq = store.index(INDEX_USER_ID).openCursor(IDBKeyRange.only(targetUser));
      cursorReq.onsuccess = () => {
        const cursor = cursorReq.result;
        if (!cursor) return;
        cursor.delete();
        cursor.continue();
      };
    });
  } catch {
    // Best-effort cache cleanup
  }
}

export async function clearAllPageCache(): Promise<void> {
  if (!hasIndexedDb()) return;
  try {
    await transact('readwrite', (store) => {
      store.clear();
    });
  } catch {
    // Best-effort cache cleanup
  }
}
