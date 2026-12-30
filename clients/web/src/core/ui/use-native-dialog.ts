import { useEffect, useRef, type SyntheticEvent } from 'react';

export interface UseNativeDialogOptions {
  onClose: () => void;
  dismissible?: boolean;
  getInitialFocus?: (dialog: HTMLDialogElement) => HTMLElement | null | undefined;
}

export function useNativeDialog({
  onClose,
  dismissible = true,
  getInitialFocus,
}: UseNativeDialogOptions) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const onCloseRef = useRef(onClose);
  const getInitialFocusRef = useRef(getInitialFocus);
  const ignoreCloseRef = useRef(false);

  useEffect(() => {
    onCloseRef.current = onClose;
    getInitialFocusRef.current = getInitialFocus;
  });

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) {
      return;
    }

    const previousFocus =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;

    ignoreCloseRef.current = false;
    if (!dialog.open) {
      dialog.showModal();
    }

    getInitialFocusRef.current?.(dialog)?.focus();

    const restoreFocus = () => {
      if (previousFocus?.isConnected) {
        previousFocus.focus();
      }
    };

    if ('closedBy' in HTMLDialogElement.prototype) {
      return () => {
        if (dialog.open) {
          ignoreCloseRef.current = true;
          dialog.close();
        }
        restoreFocus();
      };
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
      if (pressedOutside && isOutside(event) && dialog.getAttribute('closedby') !== 'none') {
        dialog.close();
      }
      pressedOutside = false;
    };

    dialog.addEventListener('pointerdown', onPointerDown);
    dialog.addEventListener('pointerup', onPointerUp);

    return () => {
      dialog.removeEventListener('pointerdown', onPointerDown);
      dialog.removeEventListener('pointerup', onPointerUp);
      if (dialog.open) {
        ignoreCloseRef.current = true;
        dialog.close();
      }
      restoreFocus();
    };
  }, []);

  const dialogProps = {
    ref: dialogRef,
    onCancel: (event: SyntheticEvent<HTMLDialogElement>) => {
      event.preventDefault();
      if (dismissible) {
        onCloseRef.current();
      }
    },
    onClose: (event: SyntheticEvent<HTMLDialogElement>) => {
      if (ignoreCloseRef.current || event.currentTarget.open) {
        return;
      }
      onCloseRef.current();
    },
    ...({ closedby: dismissible ? 'any' : 'none' } as Record<string, string>),
  };

  return { dialogRef, dialogProps };
}
