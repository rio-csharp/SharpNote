import { clearAllPageCache } from '@core/pages/page-cache';

// Local drafts intentionally use a single `${userId}:${pageId}` key.
// Known multi-tab overwrite limitations are accepted and we do not plan to expand draft complexity further.
const DB = 'sharpnote-drafts';
const STORE = 'drafts';
export const DRAFT_TTL_MS = 24 * 60 * 60 * 1000;

export interface Draft {
  userId: string;
  pageId: string;
  baseline: string;
  content: string;
  updatedAt: number;
}

export function draftKey(userId: string, pageId: string) {
  return `${userId}:${pageId}`;
}

const pendingWrites = new Map<string, { userId: string }>();
let connection: Promise<IDBDatabase> | undefined;

function openDb(): Promise<IDBDatabase> {
  connection ??= new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open(DB, 1);
    request.onupgradeneeded = () => request.result.createObjectStore(STORE, { keyPath: 'key' });
    request.onsuccess = () => {
      const db = request.result;
      db.onversionchange = db.onclose = () => {
        db.close();
        connection = undefined;
      };
      resolve(db);
    };
    request.onerror = () => reject(request.error ?? new Error('Cannot open draft storage'));
  }).catch((error) => {
    connection = undefined;
    throw error;
  });
  return connection;
}

async function transact(run: (store: IDBObjectStore) => void): Promise<void> {
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const transaction = db.transaction(STORE, 'readwrite');
    transaction.oncomplete = () => resolve();
    transaction.onabort = () => reject(transaction.error ?? new Error('Draft transaction aborted'));
    run(transaction.objectStore(STORE));
  });
}

export async function getDraft(userId: string, pageId: string): Promise<Draft | null> {
  const key = draftKey(userId, pageId);
  let result: Draft | null = null;
  await transact((store) => {
    const request = store.get(key);
    request.onsuccess = () => {
      const draft = (request.result as { draft: Draft } | undefined)?.draft;
      if (!draft) return;
      if (draft.userId !== userId || draft.pageId !== pageId) return;
      if (!Number.isFinite(draft.updatedAt) || Date.now() - draft.updatedAt >= DRAFT_TTL_MS) {
        store.delete(key);
      } else {
        result = draft;
      }
    };
  });
  return result;
}

export async function putDraft(draft: Draft, isCurrentSession = () => true): Promise<void> {
  const key = draftKey(draft.userId, draft.pageId);
  const write = { userId: draft.userId };
  pendingWrites.set(key, write);
  const current = () => pendingWrites.get(key) === write && isCurrentSession();
  const save = () =>
    transact((store) => {
      if (current()) store.put({ key, draft });
    });

  try {
    await save();
  } catch (error) {
    if (!(error instanceof DOMException) || error.name !== 'QuotaExceededError') throw error;
    if (!current()) return;
    await clearAllPageCache();
    if (current()) await save();
  } finally {
    if (pendingWrites.get(key) === write) pendingWrites.delete(key);
  }
}

export function deleteDraft(userId: string, pageId: string): Promise<void> {
  const key = draftKey(userId, pageId);
  pendingWrites.delete(key);
  return transact((store) => store.delete(key));
}

export function clearUserDrafts(userId: string): Promise<void> {
  for (const [key, write] of pendingWrites) {
    if (write.userId === userId) pendingWrites.delete(key);
  }
  return transact((store) => {
    const request = store.openCursor();
    request.onsuccess = () => {
      const cursor = request.result;
      if (!cursor) return;
      if ((cursor.value as { draft: Draft }).draft.userId === userId) cursor.delete();
      cursor.continue();
    };
  });
}
