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

    const isInside = (target: EventTarget | null): boolean => {
      if (!(target instanceof Element)) return false;
      return typeof inside === 'string'
        ? Boolean(target.closest(inside))
        : Boolean(inside?.current?.contains(target));
    };

    const onDocumentClick = (event: MouseEvent) => {
      if (!isInside(event.target)) onCloseRef.current();
    };

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== 'Escape' || event.defaultPrevented) return;
      if (
        event.target instanceof Element &&
        event.target.closest('dialog[open]') &&
        !isInside(event.target)
      ) {
        return;
      }
      event.preventDefault();
      event.stopPropagation();
      onCloseRef.current();
    };

    document.addEventListener('click', onDocumentClick);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('click', onDocumentClick);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [open, inside]);
}
