import { useEffect, useRef, type RefObject } from 'react';

export function useDismissibleMenu(
  open: boolean,
  onClose: () => void,
  inside?: RefObject<HTMLElement | null> | string,
): void {
  const onCloseRef = useRef(onClose);
  useEffect(() => {
    onCloseRef.current = onClose;
  });

  useEffect(() => {
    if (!open) {
      return;
    }

    const onDocumentClick = (event: MouseEvent) => {
      if (typeof inside === 'string') {
        if (event.target instanceof Element && event.target.closest(inside)) {
          return;
        }
      } else if (inside?.current && event.target instanceof Node && inside.current.contains(event.target)) {
        return;
      }
      onCloseRef.current();
    };

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onCloseRef.current();
      }
    };

    document.addEventListener('click', onDocumentClick);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('click', onDocumentClick);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [open, inside]);
}
