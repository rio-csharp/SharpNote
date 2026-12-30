import { useCallback, useEffect, useRef } from 'react';

export interface UseAutoScrollOptions {
  active: boolean;
  resetKey: string | null;
  deps: readonly unknown[];
}

export function useAutoScroll({ active, resetKey, deps }: UseAutoScrollOptions) {
  const listRef = useRef<HTMLDivElement | null>(null);
  const endRef = useRef<HTMLDivElement | null>(null);
  const stickToBottomRef = useRef(true);

  const scrollToBottom = useCallback(() => {
    const list = listRef.current;
    if (list) {
      list.scrollTop = list.scrollHeight;
    }
    endRef.current?.scrollIntoView?.({ block: 'end' });
  }, []);

  const handleListScroll = useCallback(() => {
    const list = listRef.current;
    if (!list) return;
    const distance = list.scrollHeight - list.scrollTop - list.clientHeight;
    stickToBottomRef.current = distance <= 32;
  }, []);

  const pinToBottom = useCallback(() => {
    stickToBottomRef.current = true;
  }, []);

  useEffect(() => {
    if (!active) return;
    stickToBottomRef.current = true;
    scrollToBottom();
    const frame = window.requestAnimationFrame(scrollToBottom);
    return () => window.cancelAnimationFrame(frame);
  }, [active, resetKey, scrollToBottom]);

  useEffect(() => {
    if (!active || !stickToBottomRef.current) return;
    scrollToBottom();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [active, scrollToBottom, ...deps]);

  return {
    listRef,
    endRef,
    handleListScroll,
    pinToBottom,
  };
}
