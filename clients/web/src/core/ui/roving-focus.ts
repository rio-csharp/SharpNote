import type { KeyboardEvent, RefObject } from 'react';

export function handleRovingKeyDown(
  event: KeyboardEvent<HTMLElement>,
  count: number,
  currentIndex: number,
  onActivate: (nextIndex: number) => void,
): void {
  if (count <= 0) return;

  let nextIndex: number | null = null;
  if (event.key === 'ArrowRight' || event.key === 'ArrowDown') {
    nextIndex = (currentIndex + 1) % count;
  } else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') {
    nextIndex = (currentIndex - 1 + count) % count;
  } else if (event.key === 'Home') {
    nextIndex = 0;
  } else if (event.key === 'End') {
    nextIndex = count - 1;
  }

  if (nextIndex !== null) {
    event.preventDefault();
    onActivate(nextIndex);
  }
}

export function handleMenuKeyDown(
  event: KeyboardEvent<HTMLElement>,
  menuRef: RefObject<HTMLElement | null>,
  onClose?: () => void,
): void {
  const container = menuRef.current;
  if (!container) return;

  if (event.key === 'Escape') {
    event.preventDefault();
    event.stopPropagation();
    onClose?.();
    return;
  }

  const items = Array.from(
    container.querySelectorAll<HTMLElement>(
      '[role="menuitem"]:not([disabled]), [role="menuitemradio"]:not([disabled]), [role="menuitemcheckbox"]:not([disabled])',
    ),
  );
  if (items.length === 0) return;

  const activeIndex = items.indexOf(document.activeElement as HTMLElement);
  let nextIndex: number | null = null;

  if (event.key === 'ArrowDown') {
    nextIndex = activeIndex < 0 ? 0 : (activeIndex + 1) % items.length;
  } else if (event.key === 'ArrowUp') {
    nextIndex = activeIndex <= 0 ? items.length - 1 : activeIndex - 1;
  } else if (event.key === 'Home') {
    nextIndex = 0;
  } else if (event.key === 'End') {
    nextIndex = items.length - 1;
  }

  if (nextIndex !== null) {
    event.preventDefault();
    items[nextIndex]?.focus();
  }
}
