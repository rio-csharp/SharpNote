import { useEffect, useRef, useState, type DragEvent } from 'react';
import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';
import type { PageTreeNode } from '@core/pages/page-api';
import { HighlightedText } from '@core/ui/HighlightedText';
import {
  ChevronRightIcon,
  MoreHorizontalIcon,
  PageFileIcon,
  PlusIcon,
} from '@core/ui/icons';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { IconPickerPopover } from './IconPickerPopover';
import { InlineTitleInput } from './InlineTitleInput';
import { usePageTreeActions } from './page-tree-context';
import {
  TREE_INDENT_PX,
  TREE_ROW_BASE_PADDING_PX,
  type DropPosition,
} from './page-tree-utils';

const ROW_ACTION_CLASS =
  'opacity-0 group-hover:pointer-events-auto group-hover:opacity-100 focus-visible:pointer-events-auto focus-visible:opacity-100 [@media(hover:none)]:pointer-events-auto [@media(hover:none)]:opacity-100';

export interface PageTreeItemProps {
  node: PageTreeNode;
  depth: number;
  baseUrl: string;
  isExpanded: boolean;
  isActive: boolean;
  isMenuOpen: boolean;
  isEditingTitle: boolean;
  isEditingIcon: boolean;
  isDragging: boolean;
  canDrag: boolean;
  highlightQuery: string;
  indicator: DropPosition | null;
  onToggleMenu: (id: string | null) => void;
  onStartEditIcon: (id: string) => void;
  onCommitIcon: (id: string, icon: string | null) => void;
  onCancelEditIcon: () => void;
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
  isEditingIcon,
  isDragging,
  canDrag,
  highlightQuery,
  indicator,
  onToggleMenu,
  onStartEditIcon,
  onCommitIcon,
  onCancelEditIcon,
  onDragStart,
  onDragEnd,
  onDragOver,
  onDrop,
}: PageTreeItemProps) {
  const t = useTranslator();
  const {
    canWrite,
    busy,
    movePending,
    onToggleExpand,
    onSelectPage,
    onStartCreateChild,
    onStartRename,
    onCommitRename,
    onCancelRename,
    onOpenMove,
    onChangeSlug,
    onCopyLink,
    onTrash,
  } = usePageTreeActions();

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
  const indentation = { paddingLeft: `${depth * TREE_INDENT_PX + TREE_ROW_BASE_PADDING_PX}px` };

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
    {
      label: copied ? t('pages.linkCopied') : t('pages.copyLink'),
      action: handleCopyLinkClick,
      keepOpenHandled: true,
    },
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
              <ChevronRightIcon
                className={`h-3.5 w-3.5 transition-transform ${isExpanded ? 'rotate-90' : ''}`}
                strokeWidth={2}
              />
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
                <PageFileIcon className={`h-4 w-4 ${isActive ? 'text-primary' : 'text-muted'}`} />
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
                  <PageFileIcon className={`h-4 w-4 ${isActive ? 'text-primary' : 'text-muted'}`} />
                )}
              </span>
            )}

            <span className="min-w-0 flex-1 truncate py-0.5">
              <HighlightedText
                text={node.title}
                query={highlightQuery}
                markClassName="rounded-xs bg-primary/20 px-0.5 text-inherit"
              />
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
            <PlusIcon className="h-3.5 w-3.5" />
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
              <MoreHorizontalIcon className="h-4 w-4" />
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
