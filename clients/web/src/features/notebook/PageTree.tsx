import { useEffect, useState, type DragEvent } from 'react';
import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';
import type { MovePageRequest, PageKind, PageTreeNode } from '@core/pages/page-api';
import {
  computeDropToRootPayload,
  computeMovePayload,
  type DropPosition,
} from './page-tree-utils';

export interface PageTreeProps {
  nodes: readonly PageTreeNode[];
  userName: string;
  notebookSlug: string;
  activePageId: string | null;
  expandedIds: ReadonlySet<string>;
  canWrite: boolean;
  allowDrag?: boolean;
  highlightQuery?: string;
  busy: boolean;
  onToggleExpand: (id: string) => void;
  onSelectPage: () => void;
  onCreateChild: (node: PageTreeNode, kind: PageKind) => void;
  onEdit: (node: PageTreeNode) => void;
  onChangeSlug: (node: PageTreeNode) => void;
  onToggleArchive: (node: PageTreeNode) => void;
  onTrash: (node: PageTreeNode) => void;
  onMove: (pageId: string, payload: MovePageRequest) => void;
}

interface DropIndicator {
  targetId: string;
  position: DropPosition;
}

const DRAG_MIME = 'application/x-sharpnote-page-id';

function resolveDropPosition(event: DragEvent<HTMLDivElement>): DropPosition {
  const rect = event.currentTarget.getBoundingClientRect();
  if (rect.height <= 0) {
    return 'inside';
  }
  const ratio = (event.clientY - rect.top) / rect.height;
  if (ratio < 0.25) {
    return 'before';
  }
  if (ratio > 0.75) {
    return 'after';
  }
  return 'inside';
}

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

export function PageTree({
  nodes,
  userName,
  notebookSlug,
  activePageId,
  expandedIds,
  canWrite,
  allowDrag = true,
  highlightQuery = '',
  busy,
  onToggleExpand,
  onSelectPage,
  onCreateChild,
  onEdit,
  onChangeSlug,
  onToggleArchive,
  onTrash,
  onMove,
}: PageTreeProps) {
  const t = useTranslator();
  const [menuId, setMenuId] = useState<string | null>(null);
  const [draggedId, setDraggedId] = useState<string | null>(null);
  const [dropIndicator, setDropIndicator] = useState<DropIndicator | null>(null);
  const [rootDropActive, setRootDropActive] = useState(false);

  const baseUrl = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}`;

  useEffect(() => {
    if (menuId === null) {
      return;
    }

    const onDocumentClick = (event: MouseEvent) => {
      if (event.target instanceof Element && !event.target.closest('[data-page-menu]')) {
        setMenuId(null);
      }
    };

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setMenuId(null);
      }
    };

    document.addEventListener('click', onDocumentClick);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('click', onDocumentClick);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [menuId]);

  function clearDragState(): void {
    setDraggedId(null);
    setDropIndicator(null);
    setRootDropActive(false);
  }

  const canDrag = canWrite && allowDrag && !busy;

  function handleDragStart(event: DragEvent<HTMLDivElement>, id: string): void {
    if (!canDrag) {
      event.preventDefault();
      return;
    }
    setMenuId(null);
    setDraggedId(id);
    event.dataTransfer.effectAllowed = 'move';
    event.dataTransfer.setData(DRAG_MIME, id);
    event.dataTransfer.setData('text/plain', id);
  }

  function readDraggedId(event: DragEvent): string | null {
    return draggedId ?? (event.dataTransfer.getData(DRAG_MIME) || null);
  }

  function handleNodeDragOver(event: DragEvent<HTMLDivElement>, targetId: string): void {
    if (!canWrite || busy) {
      return;
    }
    const sourceId = readDraggedId(event);
    if (!sourceId) {
      return;
    }

    const position = resolveDropPosition(event);
    const payload = computeMovePayload(nodes, sourceId, targetId, position);
    if (!payload) {
      if (dropIndicator?.targetId === targetId) {
        setDropIndicator(null);
      }
      return;
    }

    event.preventDefault();
    event.stopPropagation();
    event.dataTransfer.dropEffect = 'move';
    setRootDropActive(false);

    if (dropIndicator?.targetId !== targetId || dropIndicator.position !== position) {
      setDropIndicator({ targetId, position });
    }
  }

  function handleNodeDrop(event: DragEvent<HTMLDivElement>, targetId: string): void {
    event.preventDefault();
    event.stopPropagation();
    const sourceId = readDraggedId(event);
    const position =
      dropIndicator?.targetId === targetId ? dropIndicator.position : resolveDropPosition(event);
    clearDragState();

    if (!canWrite || busy || !sourceId) {
      return;
    }

    const payload = computeMovePayload(nodes, sourceId, targetId, position);
    if (payload) {
      onMove(sourceId, payload);
    }
  }

  function handleRootDragOver(event: DragEvent<HTMLDivElement>): void {
    if (!canWrite || busy) {
      return;
    }
    const sourceId = readDraggedId(event);
    if (!sourceId) {
      return;
    }

    const payload = computeDropToRootPayload(nodes, sourceId);
    if (!payload) {
      setRootDropActive(false);
      return;
    }

    event.preventDefault();
    event.dataTransfer.dropEffect = 'move';
    setDropIndicator(null);
    setRootDropActive(true);
  }

  function handleRootDrop(event: DragEvent<HTMLDivElement>): void {
    event.preventDefault();
    const sourceId = readDraggedId(event);
    clearDragState();

    if (!canWrite || busy || !sourceId) {
      return;
    }

    const payload = computeDropToRootPayload(nodes, sourceId);
    if (payload) {
      onMove(sourceId, payload);
    }
  }

  function renderNodes(list: readonly PageTreeNode[], depth: number) {
    return (
      <ul role={depth === 0 ? 'tree' : 'group'} className="flex flex-col gap-0.5">
        {list.map((node) => {
          const isFolder = node.kind === 'folder';
          const hasChildren = node.children.length > 0;
          const isExpanded = expandedIds.has(node.id);
          const isActive = !isFolder && activePageId === node.id;
          const isMenuOpen = menuId === node.id;
          const isDragging = draggedId === node.id;
          const indicator = dropIndicator?.targetId === node.id ? dropIndicator.position : null;

          return (
            <li
              key={node.id}
              role="treeitem"
              aria-expanded={isFolder || hasChildren ? isExpanded : undefined}
              aria-selected={isActive}
              className="relative"
            >
              <div
                draggable={canDrag}
                onDragStart={(event) => handleDragStart(event, node.id)}
                onDragEnd={clearDragState}
                onDragOver={(event) => handleNodeDragOver(event, node.id)}
                onDrop={(event) => handleNodeDrop(event, node.id)}
                style={{ paddingLeft: `${depth * 14 + 6}px` }}
                data-page-id={node.id}
                data-drop-position={indicator ?? undefined}
                className={`group relative flex items-center gap-1 rounded-xl pr-1.5 py-1.5 text-sm transition-colors ${
                  canDrag ? 'cursor-grab active:cursor-grabbing' : ''
                } ${
                  isActive
                    ? 'bg-primary/14 font-medium text-primary'
                    : 'text-ink hover:bg-ink/5'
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

                {isFolder ? (
                  <button
                    type="button"
                    onDoubleClick={() => onToggleExpand(node.id)}
                    className={`flex min-w-0 flex-1 cursor-pointer items-center gap-1.5 text-left select-none outline-none focus-visible:underline ${
                      node.isArchived ? 'opacity-60' : ''
                    }`}
                  >
                    <span
                      className="flex h-5 w-5 shrink-0 items-center justify-center text-muted"
                      aria-hidden="true"
                    >
                      {isExpanded ? (
                        <svg
                          className="h-4 w-4"
                          viewBox="0 0 24 24"
                          fill="none"
                          stroke="currentColor"
                          strokeWidth={1.8}
                          strokeLinecap="round"
                          strokeLinejoin="round"
                        >
                          <path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v1H5.5L3 18V7Z" />
                          <path d="M5.5 10H21l-2.2 8a2 2 0 0 1-1.9 1.5H4.5A1.5 1.5 0 0 1 3 18l2.5-8Z" />
                        </svg>
                      ) : (
                        <svg
                          className="h-4 w-4"
                          viewBox="0 0 24 24"
                          fill="none"
                          stroke="currentColor"
                          strokeWidth={1.8}
                          strokeLinecap="round"
                          strokeLinejoin="round"
                        >
                          <path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7Z" />
                        </svg>
                      )}
                    </span>
                    <span className="min-w-0 flex-1 truncate py-0.5" title={node.title}>
                      {renderHighlightedTitle(node.title, highlightQuery)}
                    </span>
                  </button>
                ) : (
                  <Link
                    to={`${baseUrl}/${encodeURIComponent(node.slug)}`}
                    onClick={onSelectPage}
                    onDoubleClick={() => onToggleExpand(node.id)}
                    title={node.title}
                    className={`flex min-w-0 flex-1 items-center gap-1.5 select-none outline-none focus-visible:underline ${
                      node.isArchived ? 'opacity-60' : ''
                    }`}
                  >
                    <span
                      className={`flex h-5 w-5 shrink-0 items-center justify-center ${
                        isActive ? 'text-primary' : 'text-muted'
                      }`}
                      aria-hidden="true"
                    >
                      <svg
                        className="h-4 w-4"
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
                    </span>
                    <span className="min-w-0 flex-1 truncate py-0.5">
                      {renderHighlightedTitle(node.title, highlightQuery)}
                    </span>
                  </Link>
                )}

                {node.isArchived && (
                  <span className="shrink-0 rounded-full bg-ink/8 px-1.5 py-0.5 text-[0.625rem] font-medium text-muted">
                    {t('pages.archived')}
                  </span>
                )}

                {hasChildren && (
                  <span
                    className={`shrink-0 rounded-full bg-ink/6 px-1.5 py-0.5 font-mono text-[0.6875rem] leading-none text-muted tabular-nums ${
                      canWrite ? (isMenuOpen ? 'hidden' : 'group-hover:hidden group-focus-within:hidden') : ''
                    }`}
                    aria-label={t('pages.childrenCount', { count: node.children.length })}
                  >
                    {node.children.length}
                  </span>
                )}

                {canWrite && (
                  <div
                    className={`shrink-0 items-center gap-0.5 ${
                      isMenuOpen
                        ? 'flex'
                        : 'hidden group-hover:flex group-focus-within:flex'
                    }`}
                  >
                    {isFolder && (
                      <>
                        <button
                          type="button"
                          className="flex h-6 w-6 cursor-pointer items-center justify-center rounded-lg text-muted hover:bg-ink/8 hover:text-ink"
                          aria-label={`${t('pages.newFolder')}: ${node.title}`}
                          title={t('pages.newFolder')}
                          disabled={busy}
                          onClick={() => onCreateChild(node, 'folder')}
                        >
                          <svg
                            className="h-3.5 w-3.5"
                            viewBox="0 0 24 24"
                            fill="none"
                            stroke="currentColor"
                            strokeWidth={1.9}
                            strokeLinecap="round"
                            strokeLinejoin="round"
                            aria-hidden="true"
                          >
                            <path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7Z" />
                            <path d="M12 10v6M9 13h6" />
                          </svg>
                        </button>
                        <button
                          type="button"
                          className="flex h-6 w-6 cursor-pointer items-center justify-center rounded-lg text-muted hover:bg-ink/8 hover:text-ink"
                          aria-label={`${t('pages.newPage')}: ${node.title}`}
                          title={t('pages.newPage')}
                          disabled={busy}
                          onClick={() => onCreateChild(node, 'document')}
                        >
                          <svg
                            className="h-3.5 w-3.5"
                            viewBox="0 0 24 24"
                            fill="none"
                            stroke="currentColor"
                            strokeWidth={1.9}
                            strokeLinecap="round"
                            strokeLinejoin="round"
                            aria-hidden="true"
                          >
                            <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8l-5-5Z" />
                            <path d="M12 11v6M9 14h6" />
                          </svg>
                        </button>
                      </>
                    )}

                    <div data-page-menu className="relative">
                      <button
                        type="button"
                        className="flex h-6 w-6 cursor-pointer items-center justify-center rounded-lg text-muted hover:bg-ink/8 hover:text-ink"
                        aria-haspopup="menu"
                        aria-expanded={isMenuOpen}
                        aria-label={`${t('pages.menu')}: ${node.title}`}
                        disabled={busy}
                        onClick={() => setMenuId((current) => (current === node.id ? null : node.id))}
                      >
                        <svg className="h-4 w-4" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                          <circle cx="5" cy="12" r="1.7" />
                          <circle cx="12" cy="12" r="1.7" />
                          <circle cx="19" cy="12" r="1.7" />
                        </svg>
                      </button>

                      {isMenuOpen && (
                        <div
                          className="menu-pop absolute top-full right-0 z-30 mt-1 flex min-w-44 flex-col overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md"
                          role="menu"
                        >
                          <button
                            className="btn btn--text w-full justify-start"
                            type="button"
                            role="menuitem"
                            onClick={() => {
                              setMenuId(null);
                              onCreateChild(node, 'document');
                            }}
                          >
                            {t('pages.newChild')}
                          </button>
                          <button
                            className="btn btn--text w-full justify-start"
                            type="button"
                            role="menuitem"
                            onClick={() => {
                              setMenuId(null);
                              onEdit(node);
                            }}
                          >
                            {t('pages.edit')}
                          </button>
                          <button
                            className="btn btn--text w-full justify-start"
                            type="button"
                            role="menuitem"
                            onClick={() => {
                              setMenuId(null);
                              onChangeSlug(node);
                            }}
                          >
                            {t('pages.changeSlug')}
                          </button>
                          <button
                            className="btn btn--text w-full justify-start"
                            type="button"
                            role="menuitem"
                            onClick={() => {
                              setMenuId(null);
                              onToggleArchive(node);
                            }}
                          >
                            {node.isArchived ? t('pages.unarchive') : t('pages.archive')}
                          </button>
                          <button
                            className="btn btn--text w-full justify-start text-error"
                            type="button"
                            role="menuitem"
                            onClick={() => {
                              setMenuId(null);
                              onTrash(node);
                            }}
                          >
                            {t('pages.trash')}
                          </button>
                        </div>
                      )}
                    </div>
                  </div>
                )}
              </div>

              {hasChildren && isExpanded && (
                <div className="mt-0.5">{renderNodes(node.children, depth + 1)}</div>
              )}
            </li>
          );
        })}
      </ul>
    );
  }

  return (
    <div
      className="flex flex-1 flex-col"
      onDragLeave={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget as Node | null)) {
          setDropIndicator(null);
        }
      }}
    >
      {renderNodes(nodes, 0)}

      {canWrite && draggedId !== null && (
        <div
          onDragOver={handleRootDragOver}
          onDragLeave={() => setRootDropActive(false)}
          onDrop={handleRootDrop}
          className={`mt-2 rounded-xl border border-dashed px-3 py-2 text-center text-xs transition-colors ${
            rootDropActive
              ? 'border-primary bg-primary/12 text-primary'
              : 'border-line-strong/45 text-muted'
          }`}
        >
          {t('pages.dropToRoot')}
        </div>
      )}
    </div>
  );
}
