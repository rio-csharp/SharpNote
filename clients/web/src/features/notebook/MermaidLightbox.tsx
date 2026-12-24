import { useCallback, useEffect, useId, useRef, useState, type PointerEvent } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { MermaidDiagram } from './MermaidDiagram';

const MIN_ZOOM = 0.25;
const MAX_ZOOM = 4;
const ZOOM_STEP = 0.25;
const WHEEL_ZOOM_STEP = 0.15;

function clampZoom(value: number): number {
  return Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, Math.round(value * 100) / 100));
}

export interface MermaidLightboxProps {
  code: string;
  title?: string;
  onClose: () => void;
}

export function MermaidLightbox({ code, title, onClose }: MermaidLightboxProps) {
  const t = useTranslator();
  const titleId = useId();
  const dialogRef = useRef<HTMLDialogElement>(null);
  const stageRef = useRef<HTMLDivElement>(null);
  const onCloseRef = useRef(onClose);
  const ignoreCloseRef = useRef(false);
  const dragRef = useRef<{
    pointerId: number;
    startX: number;
    startY: number;
    originX: number;
    originY: number;
  } | null>(null);

  const [zoom, setZoom] = useState(1);
  const [offset, setOffset] = useState({ x: 0, y: 0 });
  const [dragging, setDragging] = useState(false);

  useEffect(() => {
    onCloseRef.current = onClose;
  });

  const handleZoomIn = useCallback(() => {
    setZoom((z) => clampZoom(z + ZOOM_STEP));
  }, []);

  const handleZoomOut = useCallback(() => {
    setZoom((z) => clampZoom(z - ZOOM_STEP));
  }, []);

  const handleReset = useCallback(() => {
    setZoom(1);
    setOffset({ x: 0, y: 0 });
  }, []);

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

    const restoreFocus = () => {
      if (previousFocus?.isConnected) {
        previousFocus.focus();
      }
    };

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.ctrlKey || event.metaKey || event.altKey) {
        return;
      }
      if (event.key === '+' || event.key === '=') {
        event.preventDefault();
        handleZoomIn();
      } else if (event.key === '-' || event.key === '_') {
        event.preventDefault();
        handleZoomOut();
      } else if (event.key === '0') {
        event.preventDefault();
        handleReset();
      }
    };

    dialog.addEventListener('keydown', onKeyDown);

    if ('closedBy' in HTMLDialogElement.prototype) {
      return () => {
        dialog.removeEventListener('keydown', onKeyDown);
        if (dialog.open) {
          ignoreCloseRef.current = true;
          dialog.close();
        }
        restoreFocus();
      };
    }

    const isOutside = (event: globalThis.PointerEvent) => {
      const rect = dialog.getBoundingClientRect();
      return (
        event.clientX < rect.left ||
        event.clientX > rect.right ||
        event.clientY < rect.top ||
        event.clientY > rect.bottom
      );
    };

    let pressedOutside = false;
    const onDialogPointerDown = (event: globalThis.PointerEvent) => {
      pressedOutside = isOutside(event);
    };
    const onDialogPointerUp = (event: globalThis.PointerEvent) => {
      if (pressedOutside && isOutside(event)) {
        dialog.close();
      }
      pressedOutside = false;
    };

    dialog.addEventListener('pointerdown', onDialogPointerDown);
    dialog.addEventListener('pointerup', onDialogPointerUp);

    return () => {
      dialog.removeEventListener('keydown', onKeyDown);
      dialog.removeEventListener('pointerdown', onDialogPointerDown);
      dialog.removeEventListener('pointerup', onDialogPointerUp);
      if (dialog.open) {
        ignoreCloseRef.current = true;
        dialog.close();
      }
      restoreFocus();
    };
  }, [handleZoomIn, handleZoomOut, handleReset]);

  useEffect(() => {
    const stage = stageRef.current;
    if (!stage) {
      return;
    }

    const onWheel = (event: WheelEvent) => {
      event.preventDefault();
      const delta = event.deltaY < 0 ? WHEEL_ZOOM_STEP : -WHEEL_ZOOM_STEP;
      setZoom((z) => clampZoom(z + delta));
    };

    stage.addEventListener('wheel', onWheel, { passive: false });
    return () => stage.removeEventListener('wheel', onWheel);
  }, []);

  function handlePointerDown(event: PointerEvent<HTMLDivElement>): void {
    if (event.button !== 0) {
      return;
    }
    dragRef.current = {
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      originX: offset.x,
      originY: offset.y,
    };
    setDragging(true);
    event.currentTarget.setPointerCapture?.(event.pointerId);
  }

  function handlePointerMove(event: PointerEvent<HTMLDivElement>): void {
    const drag = dragRef.current;
    if (drag?.pointerId !== event.pointerId) {
      return;
    }
    setOffset({
      x: drag.originX + (event.clientX - drag.startX),
      y: drag.originY + (event.clientY - drag.startY),
    });
  }

  function handlePointerEnd(event: PointerEvent<HTMLDivElement>): void {
    if (dragRef.current?.pointerId !== event.pointerId) {
      return;
    }
    dragRef.current = null;
    setDragging(false);
    if (event.currentTarget.hasPointerCapture?.(event.pointerId)) {
      event.currentTarget.releasePointerCapture(event.pointerId);
    }
  }

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      closedby="any"
      onClose={() => {
        if (!ignoreCloseRef.current) {
          onCloseRef.current();
        }
      }}
      className="fixed inset-0 m-auto h-[90dvh] max-h-[90dvh] w-[94vw] max-w-none overflow-hidden rounded-2xl border border-line-strong/35 bg-surface p-0 text-ink shadow-2xl backdrop:bg-ink/40 backdrop:backdrop-blur-xs"
    >
      <div className="flex h-full flex-col">
        <div className="flex items-center justify-between gap-3 border-b border-ink/10 bg-elevated/80 px-4 py-2.5">
          <div className="flex min-w-0 items-center gap-2">
            <span id={titleId} className="truncate text-sm font-medium text-ink">
              {title?.trim() ? title : 'Mermaid'}
            </span>
          </div>

          <div className="flex shrink-0 items-center gap-1">
            <button
              type="button"
              onClick={handleZoomOut}
              disabled={zoom <= MIN_ZOOM}
              aria-label={t('editor.mermaidZoomOut')}
              title={t('editor.mermaidZoomOut')}
              className="btn btn--icon h-8 w-8 text-base disabled:opacity-40"
            >
              −
            </button>
            <button
              type="button"
              onClick={handleReset}
              aria-label={t('editor.mermaidZoomReset')}
              title={t('editor.mermaidZoomReset')}
              className="btn btn--text h-8 min-w-14 px-2 font-mono text-xs tabular-nums"
            >
              {Math.round(zoom * 100)}%
            </button>
            <button
              type="button"
              onClick={handleZoomIn}
              disabled={zoom >= MAX_ZOOM}
              aria-label={t('editor.mermaidZoomIn')}
              title={t('editor.mermaidZoomIn')}
              className="btn btn--icon h-8 w-8 text-base disabled:opacity-40"
            >
              +
            </button>
            <div className="mx-1 h-4 w-px bg-ink/12" aria-hidden="true" />
            <button
              type="button"
              onClick={() => dialogRef.current?.close()}
              aria-label={t('notebooks.close')}
              title={t('notebooks.close')}
              className="btn btn--icon h-8 w-8 text-lg"
            >
              ×
            </button>
          </div>
        </div>

        <div
          ref={stageRef}
          onPointerDown={handlePointerDown}
          onPointerMove={handlePointerMove}
          onPointerUp={handlePointerEnd}
          onPointerCancel={handlePointerEnd}
          onDoubleClick={handleReset}
          className={`relative flex min-h-0 flex-1 touch-none items-center justify-center overflow-hidden bg-surface-soft/40 p-6 select-none ${
            dragging ? 'cursor-grabbing' : 'cursor-grab'
          }`}
        >
          <div
            className="w-full origin-center transition-transform duration-75 ease-out"
            style={{
              transform: `translate3d(${offset.x}px, ${offset.y}px, 0) scale(${zoom})`,
              transitionProperty: dragging ? 'none' : 'transform',
            }}
          >
            <MermaidDiagram
              code={code}
              debounceMs={0}
              bare
              className="pointer-events-none [&_svg]:max-h-[calc(90dvh-7rem)] [&_svg]:w-auto"
            />
          </div>
        </div>

        <div className="border-t border-ink/8 bg-elevated/60 px-4 py-1.5 text-center text-[11px] text-muted">
          {t('editor.mermaidViewerHint')}
        </div>
      </div>
    </dialog>
  );
}
