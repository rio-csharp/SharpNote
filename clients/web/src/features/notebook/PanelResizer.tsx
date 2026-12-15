import {
  useEffect,
  useRef,
  type KeyboardEvent as ReactKeyboardEvent,
  type PointerEvent as ReactPointerEvent,
} from 'react';

export interface PanelResizerProps {
  label: string;
  value: number;
  min: number;
  max: number;
  defaultValue?: number;
  direction?: 1 | -1;
  onChange: (value: number) => void;
  onCommit?: (value: number) => void;
  className?: string;
}

export function PanelResizer({
  label,
  value,
  min,
  max,
  defaultValue,
  direction = 1,
  onChange,
  onCommit,
  className = '',
}: PanelResizerProps) {
  const dragRef = useRef<{ startX: number; startValue: number; latestValue: number } | null>(null);

  useEffect(() => {
    return () => {
      if (dragRef.current) {
        dragRef.current = null;
        document.body.style.cursor = '';
        document.body.style.userSelect = '';
      }
    };
  }, []);

  function clamp(next: number): number {
    return Math.min(max, Math.max(min, Math.round(next)));
  }

  function finishDrag(commit: boolean): void {
    const drag = dragRef.current;
    dragRef.current = null;
    document.body.style.cursor = '';
    document.body.style.userSelect = '';
    if (commit && drag) {
      onCommit?.(drag.latestValue);
    }
  }

  function handlePointerDown(event: ReactPointerEvent<HTMLDivElement>): void {
    if (event.button !== 0) return;
    event.preventDefault();
    event.currentTarget.setPointerCapture(event.pointerId);
    dragRef.current = { startX: event.clientX, startValue: value, latestValue: value };
    document.body.style.cursor = 'col-resize';
    document.body.style.userSelect = 'none';
  }

  function handlePointerMove(event: ReactPointerEvent<HTMLDivElement>): void {
    const drag = dragRef.current;
    if (!drag) return;
    const delta = event.clientX - drag.startX;
    const next = clamp(drag.startValue + delta * direction);
    drag.latestValue = next;
    onChange(next);
  }

  function handlePointerUp(event: ReactPointerEvent<HTMLDivElement>): void {
    if (!dragRef.current) return;
    if (event.currentTarget.hasPointerCapture(event.pointerId)) {
      event.currentTarget.releasePointerCapture(event.pointerId);
    }
    finishDrag(true);
  }

  function handlePointerCancel(event: ReactPointerEvent<HTMLDivElement>): void {
    if (!dragRef.current) return;
    if (event.currentTarget.hasPointerCapture(event.pointerId)) {
      event.currentTarget.releasePointerCapture(event.pointerId);
    }
    finishDrag(false);
  }

  function handleDoubleClick(): void {
    if (defaultValue === undefined) return;
    const next = clamp(defaultValue);
    onChange(next);
    onCommit?.(next);
  }

  function handleKeyDown(event: ReactKeyboardEvent<HTMLDivElement>): void {
    const step = event.shiftKey ? 32 : 16;
    if (event.key === 'ArrowRight') {
      event.preventDefault();
      const next = clamp(value + step * direction);
      onChange(next);
      onCommit?.(next);
    } else if (event.key === 'ArrowLeft') {
      event.preventDefault();
      const next = clamp(value - step * direction);
      onChange(next);
      onCommit?.(next);
    }
  }

  return (
    <div
      role="separator"
      aria-orientation="vertical"
      aria-label={label}
      aria-valuenow={value}
      aria-valuemin={min}
      aria-valuemax={max}
      tabIndex={0}
      onPointerDown={handlePointerDown}
      onPointerMove={handlePointerMove}
      onPointerUp={handlePointerUp}
      onPointerCancel={handlePointerCancel}
      onDoubleClick={handleDoubleClick}
      onKeyDown={handleKeyDown}
      className={`group relative z-10 w-1.5 shrink-0 -mx-[3px] cursor-col-resize touch-none items-center justify-center focus-visible:outline-none ${className}`}
    >
      <span
        aria-hidden="true"
        className="h-10 w-0.5 rounded-full bg-line-strong/45 transition-colors group-hover:bg-primary group-focus-visible:bg-primary"
      />
    </div>
  );
}
