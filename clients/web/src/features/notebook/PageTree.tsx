import { useRef, useState, type CSSProperties, type DragEvent, type ReactNode } from 'react';
import { useTranslator } from '@core/i18n/translator';
import type { PageTreeNode } from '@core/pages/page-api';
import { InlineTitleInput } from './InlineTitleInput';
import { usePageTreeActions } from './page-tree-context';
import {
  computeDropToRootPayloadFromFacts,
  computeMovePayloadFromFacts,
  createMoveFacts,
  getSubtreeHeight,
  TREE_GUIDE_BASE_OFFSET_PX,
  TREE_INDENT_PX,
  type DropPosition,
  type MoveTreeFacts,
} from './page-tree-utils';
import { PageTreeItem } from './PageTreeItem';

export interface PageTreeProps {
  nodes: readonly PageTreeNode[];
  fullTree: readonly PageTreeNode[];
  activePageId: string | null;
  expandedIds: ReadonlySet<string>;
  allowDrag?: boolean;
  highlightQuery?: string;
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

export function PageTree({
  nodes,
  fullTree,
  activePageId,
  expandedIds,
  allowDrag = true,
  highlightQuery = '',
}: PageTreeProps) {
  const t = useTranslator();
  const {
    userName,
    notebookSlug,
    canWrite,
    busy,
    movePending,
    inlineCreateParentId,
    inlineRenameId,
    onCommitInlineCreate,
    onCancelInlineCreate,
    onCommitIcon,
    onMove,
  } = usePageTreeActions();

  const [menuId, setMenuId] = useState<string | null>(null);
  const [iconEditId, setIconEditId] = useState<string | null>(null);
  const [draggedId, setDraggedId] = useState<string | null>(null);
  const dragFactsRef = useRef<{
    tree: readonly PageTreeNode[];
    sourceId: string;
    facts: MoveTreeFacts | null;
  } | null>(null);
  const [dropIndicator, setDropIndicator] = useState<DropIndicator | null>(null);
  const [rootDropActive, setRootDropActive] = useState(false);

  const baseUrl = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}`;
  const canDrag = canWrite && allowDrag && !movePending;

  function clearDragState(): void {
    setDraggedId(null);
    dragFactsRef.current = null;
    setDropIndicator(null);
    setRootDropActive(false);
  }

  function getDragFacts(sourceId: string, precomputedHeight?: number): MoveTreeFacts | null {
    const cached = dragFactsRef.current;
    if (cached?.tree === fullTree && cached.sourceId === sourceId) {
      return cached.facts;
    }
    const facts = createMoveFacts(fullTree, sourceId, precomputedHeight);
    dragFactsRef.current = { tree: fullTree, sourceId, facts };
    return facts;
  }

  function handleDragStart(event: DragEvent<HTMLDivElement>, node: PageTreeNode): void {
    if (!canDrag) {
      event.preventDefault();
      return;
    }
    setMenuId(null);
    setIconEditId(null);
    setDraggedId(node.id);
    getDragFacts(node.id, getSubtreeHeight(node));
    event.dataTransfer.effectAllowed = 'move';
    event.dataTransfer.setData(DRAG_MIME, node.id);
    event.dataTransfer.setData('text/plain', node.id);
  }

  function readDraggedId(event: DragEvent): string | null {
    return draggedId ?? (event.dataTransfer.getData(DRAG_MIME) || null);
  }

  function handleNodeDragOver(event: DragEvent<HTMLDivElement>, targetNode: PageTreeNode): void {
    if (!canDrag) {
      return;
    }
    const sourceId = readDraggedId(event);
    if (!sourceId) {
      return;
    }

    const position = resolveDropPosition(event);
    const facts = getDragFacts(sourceId);
    const payload = facts ? computeMovePayloadFromFacts(facts, targetNode.id, position) : null;
    if (!payload) {
      if (dropIndicator?.targetId === targetNode.id) {
        setDropIndicator(null);
      }
      return;
    }

    event.preventDefault();
    event.stopPropagation();
    event.dataTransfer.dropEffect = 'move';
    setRootDropActive(false);

    if (dropIndicator?.targetId !== targetNode.id || dropIndicator.position !== position) {
      setDropIndicator({ targetId: targetNode.id, position });
    }
  }

  function handleNodeDrop(event: DragEvent<HTMLDivElement>, targetNode: PageTreeNode): void {
    event.preventDefault();
    event.stopPropagation();
    const sourceId = readDraggedId(event);
    const position =
      dropIndicator?.targetId === targetNode.id ? dropIndicator.position : resolveDropPosition(event);
    const facts = sourceId ? getDragFacts(sourceId) : null;
    clearDragState();

    if (!canDrag || !sourceId || !facts) {
      return;
    }

    const payload = computeMovePayloadFromFacts(facts, targetNode.id, position);
    if (payload) {
      onMove(sourceId, payload);
    }
  }

  function handleRootDragOver(event: DragEvent<HTMLDivElement>): void {
    if (!canDrag) {
      return;
    }
    const sourceId = readDraggedId(event);
    if (!sourceId) {
      return;
    }

    const facts = getDragFacts(sourceId);
    const payload = facts ? computeDropToRootPayloadFromFacts(facts) : null;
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
    const facts = sourceId ? getDragFacts(sourceId) : null;
    clearDragState();

    if (!canDrag || !sourceId || !facts) {
      return;
    }

    const payload = computeDropToRootPayloadFromFacts(facts);
    if (payload) {
      onMove(sourceId, payload);
    }
  }

  function renderNodes(
    list: readonly PageTreeNode[],
    depth: number,
    guideLeft?: number,
    inlineChild?: ReactNode,
  ) {
    return (
      <ul
        role={depth === 0 ? 'tree' : 'group'}
        style={
          guideLeft !== undefined
            ? ({ '--tree-guide-left': `${guideLeft}px` } as CSSProperties)
            : undefined
        }
        className={
          guideLeft !== undefined
            ? 'relative flex flex-col before:pointer-events-none before:absolute before:top-0.5 before:bottom-1 before:left-[var(--tree-guide-left)] before:w-px before:bg-ink/10'
            : 'flex flex-col'
        }
      >
        {list.map((node) => {
          const hasChildren = node.children.length > 0;
          const isExpanded = expandedIds.has(node.id);
          const showInlineChild = inlineCreateParentId === node.id;

          return (
            <li
              key={node.id}
              role="treeitem"
              aria-expanded={hasChildren || showInlineChild ? isExpanded || showInlineChild : undefined}
              aria-selected={activePageId === node.id}
              className="relative"
            >
              <PageTreeItem
                node={node}
                depth={depth}
                baseUrl={baseUrl}
                isExpanded={isExpanded}
                isActive={activePageId === node.id}
                isMenuOpen={menuId === node.id}
                isEditingTitle={inlineRenameId === node.id}
                isEditingIcon={iconEditId === node.id}
                isDragging={draggedId === node.id}
                canDrag={canDrag}
                highlightQuery={highlightQuery}
                indicator={dropIndicator?.targetId === node.id ? dropIndicator.position : null}
                onToggleMenu={setMenuId}
                onStartEditIcon={(id) => {
                  setMenuId(null);
                  setIconEditId(id);
                }}
                onCommitIcon={(id, icon) => {
                  setIconEditId(null);
                  onCommitIcon(id, icon);
                }}
                onCancelEditIcon={() => setIconEditId(null)}
                onDragStart={handleDragStart}
                onDragEnd={clearDragState}
                onDragOver={handleNodeDragOver}
                onDrop={handleNodeDrop}
              />

              {(hasChildren && isExpanded) || showInlineChild
                ? renderNodes(
                    hasChildren && isExpanded ? node.children : [],
                    depth + 1,
                    depth * TREE_INDENT_PX + TREE_GUIDE_BASE_OFFSET_PX,
                    showInlineChild ? (
                      <li role="none" className="mt-0.5">
                        <InlineTitleInput
                          placeholder={t('pages.inlineTitlePlaceholder')}
                          depth={depth + 1}
                          busy={busy}
                          onConfirm={(title, onError) =>
                            onCommitInlineCreate(node.id, title, onError)
                          }
                          onCancel={onCancelInlineCreate}
                        />
                      </li>
                    ) : null,
                  )
                : null}
            </li>
          );
        })}
        {inlineChild}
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
      {nodes.length > 0 && renderNodes(nodes, 0)}

      {inlineCreateParentId === null && (
        <div className={nodes.length > 0 ? 'mt-0.5' : ''}>
          <InlineTitleInput
            placeholder={t('pages.inlineTitlePlaceholder')}
            depth={0}
            busy={busy}
            onConfirm={(title, onError) => onCommitInlineCreate(null, title, onError)}
            onCancel={onCancelInlineCreate}
          />
        </div>
      )}

      {canDrag && draggedId !== null && (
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
