import type { Editor } from '@tiptap/react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { sessionManager } from '@core/auth/session-manager';
import type { BlockResponse } from '@core/blocks/block-api';
import { deleteDraft, getDraft, putDraft, type Draft } from '@core/drafts/draft-storage';

export function draftBaseline(blocks: BlockResponse[]) {
  return JSON.stringify(
    blocks.map(({ id, version, parentBlockId }) => [id, version, parentBlockId]),
  );
}

// Accepted limitation: single-key local draft storage does not coordinate concurrent edits across multiple tabs,
// and we intentionally keep this hook minimal without further multi-tab draft enhancements.
export function usePageDraft(userId: string | undefined, pageId: string) {
  const [draft, setDraft] = useState<Draft | null | undefined>(userId ? undefined : null);
  const [failed, setFailed] = useState(false);
  const writeId = useRef(0);
  const pending = useRef<(() => void) | null>(null);
  const deadline = useRef<number | undefined>(undefined);
  const timer = useRef<number | undefined>(undefined);

  const cancel = useCallback(() => {
    window.clearTimeout(timer.current);
    window.clearTimeout(deadline.current);
    deadline.current = undefined;
    pending.current = null;
  }, []);

  const flush = useCallback(() => {
    pending.current?.();
    cancel();
  }, [cancel]);

  useEffect(() => {
    if (!userId) return;
    let active = true;
    void getDraft(userId, pageId).then(
      (value) => {
        if (active) setDraft(value);
      },
      () => {
        if (!active) return;
        setDraft(null);
        setFailed(true);
      },
    );
    window.addEventListener('pagehide', flush);
    return () => {
      active = false;
      window.removeEventListener('pagehide', flush);
      flush();
    };
  }, [userId, pageId, flush]);

  function schedule(editor: Editor, blocks: BlockResponse[]) {
    if (!userId) return;
    const generation = sessionManager.sessionGeneration();
    const doc = editor.state.doc;
    window.clearTimeout(timer.current);
    deadline.current ??= window.setTimeout(flush, 5000);
    pending.current = () => {
      const isCurrentSession = () => generation === sessionManager.sessionGeneration();
      if (!isCurrentSession()) return;
      const id = ++writeId.current;
      const reportFailure = (value: boolean) => {
        if (id === writeId.current && isCurrentSession()) setFailed(value);
      };
      void putDraft(
        {
          userId,
          pageId,
          baseline: draftBaseline(blocks),
          content: JSON.stringify(doc.toJSON()),
          updatedAt: Date.now(),
        },
        isCurrentSession,
      ).then(
        () => reportFailure(false),
        () => reportFailure(true),
      );
    };
    timer.current = window.setTimeout(flush, 500);
  }

  function remove() {
    writeId.current += 1;
    cancel();
    setDraft(null);
    if (userId) void deleteDraft(userId, pageId).catch(() => setFailed(true));
  }

  return { draft, failed, schedule, remove, flush };
}
