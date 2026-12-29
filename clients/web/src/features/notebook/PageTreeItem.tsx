import { useEffect, useLayoutEffect, useRef, useState, type DragEvent, type KeyboardEvent, type RefObject } from 'react';
import { createPortal } from 'react-dom';
import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';
import type { PageTreeNode } from '@core/pages/page-api';
import { EmojiPicker } from '@core/ui/EmojiPicker';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import type { DropPosition } from './page-tree-utils';

export const MAX_INLINE_PAGE_TITLE = 200;

const ROW_ACTION_CLASS =
  'opacity-0 group-hover:pointer-events-auto group-hover:opacity-100 focus-visible:pointer-events-auto focus-visible:opacity-100 [@media(hover:none)]:pointer-events-auto [@media(hover:none)]:opacity-100';

function renderHighlightedTitle(title: string, query: string) {
  const trimmed = query.trim();
  if (!trimmed) {
    return title;
  }

  const lowerTitle = title.toLowerCase();
  const lowerQuery = trimmed.toLowerCase();
  const parts: (string | { match: string; key: number })[] = [];
  let cursor = 0;

  while (cursor < title.length) {
    const index = lowerTitle.indexOf(lowerQuery, cursor);
    if (index === -1) {
      parts.push(title.slice(cursor));
      break;
    }
    if (index > cursor) {
      parts.push(title.slice(cursor, index));
    }
    parts.push({ match: title.slice(index, index + trimmed.length), key: index });
    cursor = index + trimmed.length;
  }

  if (parts.length === 1 && typeof parts[0] === 'string') {
    return title;
  }

  return parts.map((part) =>
    typeof part === 'string' ? (
      part
    ) : (
      <mark key={part.key} className="rounded-xs bg-primary/20 px-0.5 text-inherit">
        {part.match}
      </mark>
    ),
  );
}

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
      style={{ paddingLeft: `${depth * 14 + 6}px` }}
      className="flex items-center gap-1.5 rounded-xl bg-primary/8 py-1 pr-2"
    >
      <span className="h-5 w-5 shrink-0" aria-hidden="true" />
      <span className="flex h-5 w-5 shrink-0 items-center justify-center text-muted" aria-hidden="true">
        <svg className="h-4 w-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.8} strokeLinecap="round" strokeLinejoin="round">
          <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8l-5-5Z" />
          <path d="M14 3v5h5" />
        </svg>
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

export interface PageTreeItemProps {
  node: PageTreeNode;
  depth: number;
  baseUrl: string;
  isExpanded: boolean;
  isActive: boolean;
  isMenuOpen: boolean;
  isEditingTitle: boolean;
  busy: boolean;
  isEditingIcon: boolean;
  isDragging: boolean;
  canWrite: boolean;
  canDrag: boolean;
  movePending: boolean;
  highlightQuery: string;
  indicator: DropPosition | null;
  onToggleExpand: (id: string) => void;
  onSelectPage: () => void;
  onToggleMenu: (id: string | null) => void;
  onStartCreateChild: (node: PageTreeNode) => void;
  onStartRename: (id: string) => void;
  onCommitRename: (id: string, title: string, onError: () => void) => void;
  onCancelRename: () => void;
  onStartEditIcon: (id: string) => void;
  onCommitIcon: (id: string, icon: string | null) => void;
  onCancelEditIcon: () => void;
  onOpenMove: (node: PageTreeNode) => void;
  onChangeSlug: (node: PageTreeNode) => void;
  onCopyLink: (node: PageTreeNode) => void;
  onTrash: (node: PageTreeNode) => void;
  onDragStart: (event: DragEvent<HTMLDivElement>, node: PageTreeNode) => void;
  onDragEnd: () => void;
  onDragOver: (event: DragEvent<HTMLDivElement>, node: PageTreeNode) => void;
  onDrop: (event: DragEvent<HTMLDivElement>, node: PageTreeNode) => void;
}

export function PageTreeItem({
  node,
  depth,
  baseUrl,
  isExpanded,
  isActive,
  isMenuOpen,
  isEditingTitle,
  busy,
  isEditingIcon,
  isDragging,
  canWrite,
  canDrag,
  movePending,
  highlightQuery,
  indicator,
  onToggleExpand,
  onSelectPage,
  onToggleMenu,
  onStartCreateChild,
  onStartRename,
  onCommitRename,
  onCancelRename,
  onStartEditIcon,
  onCommitIcon,
  onCancelEditIcon,
  onOpenMove,
  onChangeSlug,
  onCopyLink,
  onTrash,
  onDragStart,
  onDragEnd,
  onDragOver,
  onDrop,
}: PageTreeItemProps) {
  const t = useTranslator();
  const menuRef = useRef<HTMLDivElement>(null);
  const iconButtonRef = useRef<HTMLButtonElement>(null);
  const [copyFeedback, setCopyFeedback] = useState(0);
  const copied = copyFeedback > 0;

  useDismissibleMenu(isMenuOpen, () => onToggleMenu(null), '[data-page-menu]');

  useEffect(() => {
    if (copyFeedback === 0) {
      return;
    }
    const timer = window.setTimeout(() => setCopyFeedback(0), 1200);
    return () => window.clearTimeout(timer);
  }, [copyFeedback]);

  const hasChildren = node.children.length > 0;
  const rowClass = `flex w-full min-w-0 items-center gap-1.5 py-1.5 ${
    canWrite ? 'pr-14' : hasChildren ? 'pr-9' : 'pr-1.5'
  } ${isDragging ? 'cursor-grabbing!' : ''}`;
  const linkClass = `flex min-w-0 flex-1 cursor-pointer items-center gap-1.5 text-left select-none outline-none focus-visible:underline ${
    isDragging ? 'cursor-grabbing!' : ''
  }`;
  const indentation = { paddingLeft: `${depth * 14 + 6}px` };

  function handleCopyLinkClick(): void {
    onCopyLink(node);
    setCopyFeedback((current) => current + 1);
    onToggleMenu(null);
  }

  const menuItems = [
    { label: t('pages.newChild'), action: () => onStartCreateChild(node) },
    { label: t('pages.rename'), action: () => onStartRename(node.id) },
    { label: t('pages.icon'), action: () => onStartEditIcon(node.id) },
    {
      label: t('pages.moveTo'),
      disabled: movePending,
      action: () => onOpenMove(node),
    },
    { label: t('pages.changeSlug'), action: () => onChangeSlug(node) },
    { label: copied ? t('pages.linkCopied') : t('pages.copyLink'), action: handleCopyLinkClick, keepOpenHandled: true },
    { label: t('pages.trash'), danger: true, action: () => onTrash(node) },
  ];

  return (
    <div
      draggable={canDrag && !isEditingTitle && !isEditingIcon}
      onDragStart={(event) => onDragStart(event, node)}
      onDragEnd={onDragEnd}
      onDragOver={(event) => onDragOver(event, node)}
      onDrop={(event) => onDrop(event, node)}
      data-page-id={node.id}
      data-drop-position={indicator ?? undefined}
      className={`group relative rounded-xl text-sm transition-colors ${isMenuOpen || isEditingIcon ? 'z-20' : ''} ${
        isActive ? 'bg-primary/14 font-medium text-primary' : 'text-ink hover:bg-ink/5'
      } ${isDragging ? 'opacity-45' : ''} ${
        indicator === 'inside' ? 'ring-2 ring-primary bg-primary/10' : ''
      }`}
    >
      {indicator === 'before' && (
        <span
          aria-hidden="true"
          className="pointer-events-none absolute inset-x-2 -top-0.5 h-0.5 rounded-full bg-primary"
        />
      )}
      {indicator === 'after' && (
        <span
          aria-hidden="true"
          className="pointer-events-none absolute inset-x-2 -bottom-0.5 h-0.5 rounded-full bg-primary"
        />
      )}

      {isEditingTitle ? (
        <InlineTitleInput
          initialValue={node.title}
          placeholder={t('pages.inlineTitlePlaceholder')}
          depth={depth}
          busy={busy}
          onConfirm={(title, onError) => onCommitRename(node.id, title, onError)}
          onCancel={onCancelRename}
        />
      ) : (
        <div style={indentation} className={rowClass}>
          {hasChildren ? (
            <button
              type="button"
              aria-label={isExpanded ? t('pages.collapse') : t('pages.expand')}
              aria-expanded={isExpanded}
              onClick={() => onToggleExpand(node.id)}
              className="flex h-5 w-5 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted hover:bg-ink/8 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
            >
              <svg
                className={`h-3.5 w-3.5 transition-transform ${isExpanded ? 'rotate-90' : ''}`}
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={2}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <path d="m9 18 6-6-6-6" />
              </svg>
            </button>
          ) : (
            <span className="h-5 w-5 shrink-0" aria-hidden="true" />
          )}

          {canWrite && (
            <button
              ref={iconButtonRef}
              type="button"
              aria-label={`${t('pages.icon')}: ${node.title}`}
              aria-haspopup="dialog"
              aria-expanded={isEditingIcon}
              title={t('pages.icon')}
              onClick={() => {
                if (isEditingIcon) {
                  onCancelEditIcon();
                } else {
                  onStartEditIcon(node.id);
                }
              }}
              className={`flex h-5 w-5 shrink-0 cursor-pointer items-center justify-center rounded-md transition-colors focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary ${
                isEditingIcon ? 'bg-primary/18 ring-1 ring-primary/40' : 'hover:bg-ink/10'
              }`}
            >
              {node.icon ? (
                <span className="text-sm leading-none" aria-hidden="true">
                  {node.icon}
                </span>
              ) : (
                <svg
                  className={`h-4 w-4 ${isActive ? 'text-primary' : 'text-muted'}`}
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth={1.8}
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  aria-hidden="true"
                >
                  <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8l-5-5Z" />
                  <path d="M14 3v5h5" />
                </svg>
              )}
            </button>
          )}

          <Link
            to={`${baseUrl}/${encodeURIComponent(node.slug)}`}
            onClick={onSelectPage}
            onKeyDown={(event) => {
              if (event.key === 'F2' && canWrite) {
                event.preventDefault();
                onStartRename(node.id);
                return;
              }
              if (!hasChildren) return;
              if (event.key === 'ArrowRight' && !isExpanded) {
                event.preventDefault();
                onToggleExpand(node.id);
              } else if (event.key === 'ArrowLeft' && isExpanded) {
                event.preventDefault();
                onToggleExpand(node.id);
              }
            }}
            title={node.title}
            className={linkClass}
          >
            {!canWrite && (
              <span className="flex h-5 w-5 shrink-0 items-center justify-center" aria-hidden="true">
                {node.icon ? (
                  <span className="text-sm leading-none">{node.icon}</span>
                ) : (
                  <svg
                    className={`h-4 w-4 ${isActive ? 'text-primary' : 'text-muted'}`}
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth={1.8}
                    strokeLinecap="round"
                    strokeLinejoin="round"
                  >
                    <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8l-5-5Z" />
                    <path d="M14 3v5h5" />
                  </svg>
                )}
              </span>
            )}

            <span className="min-w-0 flex-1 truncate py-0.5">
              {renderHighlightedTitle(node.title, highlightQuery)}
            </span>
          </Link>
        </div>
      )}

      {isEditingIcon && (
        <IconPickerPopover
          key={`${node.id}:${node.icon ?? ''}`}
          anchorRef={iconButtonRef}
          initialIcon={node.icon ?? ''}
          onSave={(icon) => onCommitIcon(node.id, icon)}
          onCancel={onCancelEditIcon}
        />
      )}

      {!isEditingTitle && hasChildren && (
        <span
          className={`pointer-events-none absolute top-1/2 right-1.5 -translate-y-1/2 rounded-full bg-ink/6 px-1.5 py-0.5 font-mono text-[0.6875rem] leading-none text-muted tabular-nums ${
            canWrite
              ? 'group-hover:invisible group-has-[[data-page-actions]_:focus-visible]:invisible [@media(hover:none)]:invisible'
              : ''
          }`}
          title={t('pages.childrenCount', { count: node.children.length })}
          aria-hidden="true"
        >
          {node.children.length}
        </span>
      )}

      {!isEditingTitle && canWrite && (
        <div
          data-page-actions
          className="pointer-events-none absolute top-1/2 right-1.5 flex -translate-y-1/2 items-center gap-0.5"
        >
          <button
            type="button"
            className={`flex h-6 w-6 cursor-pointer items-center justify-center rounded-lg text-muted hover:bg-ink/8 hover:text-ink ${ROW_ACTION_CLASS}`}
            aria-label={`${t('pages.newChild')}: ${node.title}`}
            title={t('pages.newChild')}
            onClick={() => onStartCreateChild(node)}
          >
            <svg
              className="h-3.5 w-3.5"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              strokeWidth={2}
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
            >
              <path d="M12 5v14M5 12h14" />
            </svg>
          </button>

          <div data-page-menu className="relative">
            <button
              type="button"
              className={`flex h-6 w-6 cursor-pointer items-center justify-center rounded-lg text-muted hover:bg-ink/8 hover:text-ink ${ROW_ACTION_CLASS}`}
              aria-haspopup="menu"
              aria-expanded={isMenuOpen}
              aria-label={`${t('pages.menu')}: ${node.title}`}
              onClick={() => onToggleMenu(isMenuOpen ? null : node.id)}
            >
              <svg className="h-4 w-4" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <circle cx="5" cy="12" r="1.7" />
                <circle cx="12" cy="12" r="1.7" />
                <circle cx="19" cy="12" r="1.7" />
              </svg>
            </button>

            {isMenuOpen && (
              <div
                ref={menuRef}
                className="menu-pop pointer-events-auto absolute top-full right-0 z-30 mt-1 flex min-w-44 flex-col overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md"
                role="menu"
                onKeyDown={(event) => handleMenuKeyDown(event, menuRef, () => onToggleMenu(null))}
              >
                {menuItems.map((item) => (
                  <button
                    key={item.label}
                    className={`btn btn--text w-full justify-start${item.danger ? ' text-error' : ''}`}
                    type="button"
                    role="menuitem"
                    disabled={item.disabled}
                    onClick={() => {
                      if (!item.keepOpenHandled) {
                        onToggleMenu(null);
                      }
                      item.action();
                    }}
                  >
                    {item.label}
                  </button>
                ))}
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  );
}

const ICON_POPOVER_WIDTH = 356;
const ICON_POPOVER_FALLBACK_HEIGHT = 410;
const ICON_POPOVER_MARGIN = 8;

function IconPickerPopover({
  anchorRef,
  initialIcon,
  onSave,
  onCancel,
}: {
  anchorRef: RefObject<HTMLButtonElement | null>;
  initialIcon: string;
  onSave: (icon: string | null) => void;
  onCancel: () => void;
}) {
  const t = useTranslator();
  const popoverRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const [iconDraft, setIconDraft] = useState(initialIcon);
  const [position, setPosition] = useState<{ top: number; left: number } | null>(null);
  const composingRef = useRef(false);
  const onCancelRef = useRef(onCancel);

  useEffect(() => {
    onCancelRef.current = onCancel;
  });

  useLayoutEffect(() => {
    function updatePosition(): void {
      const anchor = anchorRef.current;
      if (!anchor) {
        return;
      }
      const rect = anchor.getBoundingClientRect();
      const measuredHeight = popoverRef.current?.offsetHeight ?? 0;
      const popoverHeight = measuredHeight > 0 ? measuredHeight : ICON_POPOVER_FALLBACK_HEIGHT;
      const popoverWidth = Math.min(ICON_POPOVER_WIDTH, window.innerWidth - ICON_POPOVER_MARGIN * 2);

      const left = Math.min(
        Math.max(ICON_POPOVER_MARGIN, rect.left),
        Math.max(ICON_POPOVER_MARGIN, window.innerWidth - popoverWidth - ICON_POPOVER_MARGIN),
      );

      const spaceBelow = window.innerHeight - rect.bottom - ICON_POPOVER_MARGIN;
      const top =
        spaceBelow >= popoverHeight || rect.top < popoverHeight + ICON_POPOVER_MARGIN
          ? Math.min(rect.bottom + 6, Math.max(ICON_POPOVER_MARGIN, window.innerHeight - popoverHeight - ICON_POPOVER_MARGIN))
          : Math.max(ICON_POPOVER_MARGIN, rect.top - popoverHeight - 6);

      setPosition((prev) => (prev?.top === top && prev.left === left ? prev : { top, left }));
    }

    function handleScroll(event: Event): void {
      if (popoverRef.current?.contains(event.target as Node | null)) {
        return;
      }
      updatePosition();
    }

    updatePosition();
    let resizeObserver: ResizeObserver | null = null;
    if (typeof ResizeObserver !== 'undefined' && popoverRef.current) {
      resizeObserver = new ResizeObserver(updatePosition);
      resizeObserver.observe(popoverRef.current);
    }
    window.addEventListener('resize', updatePosition);
    window.addEventListener('scroll', handleScroll, true);
    return () => {
      resizeObserver?.disconnect();
      window.removeEventListener('resize', updatePosition);
      window.removeEventListener('scroll', handleScroll, true);
    };
  }, [anchorRef]);

  useEffect(() => {
    inputRef.current?.focus();
    inputRef.current?.select();
  }, []);

  useEffect(() => {
    function onPointerDown(event: PointerEvent): void {
      const target = event.target as Node | null;
      if (!target) {
        return;
      }
      if (popoverRef.current?.contains(target) || anchorRef.current?.contains(target)) {
        return;
      }
      onCancelRef.current();
    }

    function onKeyDown(event: globalThis.KeyboardEvent): void {
      if (event.key !== 'Escape' || event.defaultPrevented) {
        return;
      }
      event.preventDefault();
      event.stopPropagation();
      onCancelRef.current();
      anchorRef.current?.focus();
    }

    document.addEventListener('pointerdown', onPointerDown, true);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('pointerdown', onPointerDown, true);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [anchorRef]);

  function handleCancel(): void {
    onCancel();
    anchorRef.current?.focus();
  }

  function handleSave(icon: string | null): void {
    onSave(icon);
    anchorRef.current?.focus();
  }

  function submit(): void {
    if (composingRef.current) {
      return;
    }
    handleSave(iconDraft.trim() || null);
  }

  function handleKeyDown(event: KeyboardEvent<HTMLInputElement>): void {
    if (event.nativeEvent.isComposing || composingRef.current || event.keyCode === 229) {
      return;
    }
    if (event.key === 'Enter') {
      event.preventDefault();
      submit();
    } else if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      handleCancel();
    }
  }

  const content = (
    <div
      ref={popoverRef}
      role="dialog"
      aria-label={t('pages.icon')}
      style={
        position
          ? { top: `${position.top}px`, left: `${position.left}px` }
          : { top: '-9999px', left: '-9999px' }
      }
      className="menu-pop fixed z-50 flex w-[22.25rem] max-w-[calc(100vw-1rem)] flex-col gap-2.5 rounded-2xl border border-line-strong/40 bg-elevated p-3 shadow-xl backdrop-blur-md"
    >
      <form
        onSubmit={(event) => {
          event.preventDefault();
          submit();
        }}
        className="flex items-center gap-1.5"
      >
        <input
          ref={inputRef}
          type="text"
          value={iconDraft}
          placeholder={t('pages.iconPlaceholder')}
          aria-label={t('pages.iconPlaceholder')}
          onChange={(event) => setIconDraft(event.target.value)}
          onCompositionStart={() => {
            composingRef.current = true;
          }}
          onCompositionEnd={() => {
            composingRef.current = false;
          }}
          onKeyDown={handleKeyDown}
          className="h-8 min-w-0 flex-1 rounded-xl border border-line-strong/45 bg-surface-soft px-2.5 text-sm text-ink transition-colors outline-none placeholder:text-muted hover:border-primary/50 focus:border-primary focus:bg-card focus:ring-2 focus:ring-primary/20"
        />
        <button
          type="button"
          onClick={handleCancel}
          className="btn btn--text h-8 shrink-0 px-2 text-xs"
        >
          {t('notebooks.cancel')}
        </button>
        <button type="submit" className="btn btn--filled h-8 shrink-0 px-3 text-xs">
          {t('pages.iconSave')}
        </button>
      </form>
      <EmojiPicker
        embedded
        selected={iconDraft}
        onSelect={(emoji) => handleSave(emoji)}
      />
      {initialIcon && (
        <div className="border-t border-ink/8 pt-2">
          <button
            type="button"
            onClick={() => handleSave(null)}
            className="flex w-full cursor-pointer items-center justify-center gap-1.5 rounded-xl bg-ink/4 px-2.5 py-1.5 text-xs font-medium text-muted transition-colors hover:bg-error-soft hover:text-on-error-soft"
          >
            <svg
              className="h-3.5 w-3.5 shrink-0"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              strokeWidth={1.8}
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
            >
              <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8l-5-5Z" />
              <path d="M14 3v5h5" />
            </svg>
            <span>{t('pages.iconClear')}</span>
          </button>
        </div>
      )}
    </div>
  );

  return createPortal(content, document.body);
}
