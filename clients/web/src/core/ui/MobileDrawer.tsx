import { useEffect, useRef, type ReactNode } from 'react';

export interface MobileDrawerProps {
  side: 'left' | 'right';
  label: string;
  onClose: () => void;
  closeAt: string;
  children: ReactNode;
}

const FOCUSABLE_SELECTOR =
  'input:not([disabled]), textarea:not([disabled]), select:not([disabled]), button:not([disabled]), a[href], [tabindex]:not([tabindex="-1"])';

export function MobileDrawer({ side, label, onClose, closeAt, children }: MobileDrawerProps) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const panelRef = useRef<HTMLElement>(null);
  const onCloseRef = useRef(onClose);
  const ignoreCloseRef = useRef(false);

  useEffect(() => {
    onCloseRef.current = onClose;
  });

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) {
      return;
    }

    const desktop = window.matchMedia?.(closeAt);
    if (desktop?.matches) {
      onCloseRef.current();
      return;
    }
    const onBreakpointChange = (event: MediaQueryListEvent) => {
      if (event.matches) onCloseRef.current();
    };
    desktop?.addEventListener('change', onBreakpointChange);

    const previousFocus =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;

    ignoreCloseRef.current = false;
    if (!dialog.open) {
      dialog.showModal();
    }

    const autoTarget =
      panelRef.current?.querySelector<HTMLElement>('[data-autofocus], [autofocus]') ??
      panelRef.current?.querySelector<HTMLElement>(FOCUSABLE_SELECTOR) ??
      dialog;
    autoTarget.focus();

    const cleanup = () => {
      desktop?.removeEventListener('change', onBreakpointChange);
      if (dialog.open) {
        ignoreCloseRef.current = true;
        dialog.close();
      }
      if (previousFocus?.isConnected) {
        previousFocus.focus();
      }
    };

    if ('closedBy' in HTMLDialogElement.prototype) {
      return cleanup;
    }

    const isOutside = (event: PointerEvent) => {
      const rect = dialog.getBoundingClientRect();
      return (
        event.clientX < rect.left ||
        event.clientX > rect.right ||
        event.clientY < rect.top ||
        event.clientY > rect.bottom
      );
    };

    let pressedOutside = false;
    const onPointerDown = (event: PointerEvent) => {
      pressedOutside = isOutside(event);
    };
    const onPointerUp = (event: PointerEvent) => {
      if (pressedOutside && isOutside(event)) {
        dialog.close();
      }
      pressedOutside = false;
    };

    dialog.addEventListener('pointerdown', onPointerDown);
    dialog.addEventListener('pointerup', onPointerUp);

    return () => {
      dialog.removeEventListener('pointerdown', onPointerDown);
      dialog.removeEventListener('pointerup', onPointerUp);
      cleanup();
    };
  }, [closeAt]);

  const alignClass = side === 'right' ? 'ml-auto mr-0' : 'ml-0 mr-auto';

  return (
    <dialog
      ref={dialogRef}
      tabIndex={-1}
      data-drawer={side}
      aria-label={label}
      onCancel={(event) => {
        event.preventDefault();
        onCloseRef.current();
      }}
      onClose={(event) => {
        if (ignoreCloseRef.current || event.currentTarget.open) {
          return;
        }
        onCloseRef.current();
      }}
      className={`my-0 h-dvh max-h-dvh w-72 max-w-[85vw] overflow-visible bg-transparent p-0 focus:outline-none ${alignClass}`}
      {...({ closedby: 'any' } as Record<string, string>)}
    >
      <aside
        ref={panelRef}
        aria-label={label}
        className="flex h-full w-full flex-col bg-elevated shadow-xl"
      >
        {children}
      </aside>
    </dialog>
  );
}
