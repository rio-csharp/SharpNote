import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { PageFileIcon } from '@core/ui/icons';
import { TREE_INDENT_PX, TREE_ROW_BASE_PADDING_PX } from './page-tree-utils';

export const MAX_INLINE_PAGE_TITLE = 200;

export interface InlineTitleInputProps {
  initialValue?: string;
  placeholder: string;
  depth: number;
  busy?: boolean;
  onConfirm: (title: string, onError: () => void) => void;
  onCancel: () => void;
}

export function InlineTitleInput({
  initialValue = '',
  placeholder,
  depth,
  busy = false,
  onConfirm,
  onCancel,
}: InlineTitleInputProps) {
  const [value, setValue] = useState(initialValue);
  const inputRef = useRef<HTMLInputElement>(null);
  const composingRef = useRef(false);
  const settledRef = useRef(false);

  useEffect(() => {
    const el = inputRef.current;
    if (el) {
      el.focus();
      el.select();
    }
  }, []);

  function commit(): void {
    if (settledRef.current || busy) {
      return;
    }
    const trimmed = value.trim();
    if (!trimmed || trimmed.length > MAX_INLINE_PAGE_TITLE || trimmed === initialValue) {
      settledRef.current = true;
      onCancel();
      return;
    }
    settledRef.current = true;
    onConfirm(trimmed, () => {
      settledRef.current = false;
    });
  }

  function cancel(): void {
    if (settledRef.current) {
      return;
    }
    settledRef.current = true;
    onCancel();
  }

  function handleKeyDown(event: KeyboardEvent<HTMLInputElement>): void {
    if (event.nativeEvent.isComposing || composingRef.current || event.keyCode === 229) {
      return;
    }
    if (event.key === 'Enter') {
      event.preventDefault();
      commit();
    } else if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      cancel();
    }
  }

  return (
    <div
      style={{ paddingLeft: `${depth * TREE_INDENT_PX + TREE_ROW_BASE_PADDING_PX}px` }}
      className="flex items-center gap-1.5 rounded-xl bg-primary/8 py-1 pr-2"
    >
      <span className="h-5 w-5 shrink-0" aria-hidden="true" />
      <span className="flex h-5 w-5 shrink-0 items-center justify-center text-muted" aria-hidden="true">
        <PageFileIcon className="h-4 w-4" />
      </span>
      <input
        ref={inputRef}
        type="text"
        value={value}
        maxLength={MAX_INLINE_PAGE_TITLE}
        placeholder={placeholder}
        aria-label={placeholder}
        disabled={busy}
        onChange={(event) => setValue(event.target.value)}
        onCompositionStart={() => {
          composingRef.current = true;
        }}
        onCompositionEnd={() => {
          composingRef.current = false;
        }}
        onKeyDown={handleKeyDown}
        onBlur={commit}
        className="min-w-0 flex-1 rounded-md border border-primary/40 bg-card px-1.5 py-0.5 text-sm text-ink outline-none focus:border-primary"
      />
    </div>
  );
}
