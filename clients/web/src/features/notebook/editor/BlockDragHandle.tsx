import type { Editor } from '@tiptap/react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { createTempBlockId } from './block-adapter';

interface BlockPosition {
  index: number;
  top: number;
}

export interface BlockDragHandleProps {
  editor: Editor;
  containerRef: React.RefObject<HTMLDivElement | null>;
}

function getTopLevelBlocks(editor: Editor): { index: number; pos: number; nodeSize: number }[] {
  const result: { index: number; pos: number; nodeSize: number }[] = [];
  let offset = 0;
  for (let i = 0; i < editor.state.doc.childCount; i += 1) {
    const child = editor.state.doc.child(i);
    result.push({ index: i, pos: offset, nodeSize: child.nodeSize });
    offset += child.nodeSize;
  }
  return result;
}

function locateBlock(
  children: HTMLCollection,
  y: number,
  mode: 'hover' | 'drop',
): BlockPosition | null {
  let low = 0;
  let high = children.length;
  let next: BlockPosition | null = null;
  let bottom = 0;

  while (low < high) {
    const mid = Math.floor((low + high) / 2);
    let index = mid;
    // Folded blocks have no layout box, so compare against the next visible sibling.
    while (index < high && children[index]!.classList.contains('sn-heading-folded-child')) {
      index++;
    }
    if (index === high) {
      high = mid;
      continue;
    }

    const rect = children[index]!.getBoundingClientRect();
    const before = mode === 'hover' ? y <= rect.bottom + 4 : y < rect.top + rect.height / 2;
    if (before) {
      next = { index, top: rect.top };
      high = mid;
    } else {
      bottom = rect.bottom;
      low = index + 1;
    }
  }

  if (mode === 'hover') return next && y >= next.top - 4 ? next : null;
  return next ? { index: next.index, top: next.top - 2 } : { index: children.length, top: bottom + 2 };
}

export function BlockDragHandle({ editor, containerRef }: BlockDragHandleProps) {
  const t = useTranslator();
  const [hovered, setHovered] = useState<BlockPosition | null>(null);
  const [menuOpen, setMenuOpen] = useState(false);
  const [draggingIndex, setDraggingIndex] = useState<number | null>(null);
  const [dropIndicator, setDropIndicator] = useState<BlockPosition | null>(null);
  const dropIndexRef = useRef<number | null>(null);
  const menuRef = useRef<HTMLDivElement>(null);

  const moveTopLevelBlock = useCallback(
    (fromIndex: number, toIndex: number): void => {
      if (editor.isDestroyed || !editor.isInitialized) return;
      const blocks = getTopLevelBlocks(editor);
      const source = blocks[fromIndex];
      if (!source) return;
      if (toIndex === fromIndex || toIndex === fromIndex + 1) return;

      const { tr, doc } = editor.state;
      const node = doc.child(fromIndex);

      const targetBlock = blocks[toIndex];
      const insertPosBeforeDelete = targetBlock ? targetBlock.pos : doc.content.size;

      if (toIndex > fromIndex) {
        tr.insert(insertPosBeforeDelete, node);
        tr.delete(source.pos, source.pos + source.nodeSize);
      } else {
        tr.delete(source.pos, source.pos + source.nodeSize);
        tr.insert(insertPosBeforeDelete, node);
      }

      editor.view.dispatch(tr.scrollIntoView());
    },
    [editor],
  );

  useDismissibleMenu(menuOpen, () => setMenuOpen(false), '[data-block-drag-handle]');

  useEffect(() => {
    const container = containerRef.current;
    if (!container || editor.isDestroyed || !editor.isInitialized || !editor.isEditable) {
      return;
    }

    if (menuOpen || draggingIndex !== null) return;

    const showHandle = (index: number, blockTop: number) => {
      const top = blockTop - container.getBoundingClientRect().top + 3;
      setHovered((prev) => (prev?.index === index && prev.top === top ? prev : { index, top }));
    };

    const onMouseMove = (event: MouseEvent) => {
      if (editor.isDestroyed || !editor.isInitialized) return;
      const block = locateBlock(editor.view.dom.children, event.clientY, 'hover');
      if (block) showHandle(block.index, block.top);
    };

    const onMouseLeave = () => setHovered(null);

    const updateFromSelection = () => {
      if (editor.isDestroyed || !editor.isInitialized) return;
      const { $from } = editor.state.selection;
      if ($from.depth < 1) return;
      const index = $from.index(0);
      const el = editor.view.dom.children[index];
      if (el) showHandle(index, el.getBoundingClientRect().top);
    };

    container.addEventListener('mousemove', onMouseMove);
    container.addEventListener('mouseleave', onMouseLeave);
    editor.on('selectionUpdate', updateFromSelection);
    editor.on('focus', updateFromSelection);
    return () => {
      container.removeEventListener('mousemove', onMouseMove);
      container.removeEventListener('mouseleave', onMouseLeave);
      editor.off('selectionUpdate', updateFromSelection);
      editor.off('focus', updateFromSelection);
    };
  }, [editor, containerRef, menuOpen, draggingIndex]);

  useEffect(() => {
    if (draggingIndex === null) {
      return;
    }
    const container = containerRef.current;
    if (!container || editor.isDestroyed || !editor.isInitialized) {
      return;
    }

    const onDragOver = (event: DragEvent) => {
      event.preventDefault();
      if (editor.isDestroyed) return;
      const block = locateBlock(editor.view.dom.children, event.clientY, 'drop');
      if (!block) return;
      const { index } = block;
      const top = block.top - container.getBoundingClientRect().top;
      dropIndexRef.current = index;
      setDropIndicator((prev) => (prev?.index === index && prev.top === top ? prev : { index, top }));
    };

    const onDrop = (event: DragEvent) => {
      event.preventDefault();
      if (dropIndexRef.current !== null) {
        moveTopLevelBlock(draggingIndex, dropIndexRef.current);
      }
      dropIndexRef.current = null;
      setDraggingIndex(null);
      setDropIndicator(null);
    };

    container.addEventListener('dragover', onDragOver);
    container.addEventListener('drop', onDrop);
    return () => {
      container.removeEventListener('dragover', onDragOver);
      container.removeEventListener('drop', onDrop);
    };
  }, [draggingIndex, containerRef, editor, moveTopLevelBlock]);

  function handleDuplicate(): void {
    if (!hovered) return;
    const blocks = getTopLevelBlocks(editor);
    const info = blocks[hovered.index];
    if (!info) return;
    const node = editor.state.doc.child(hovered.index);
    const copy = node.type.create(
      { ...node.attrs, blockId: createTempBlockId() },
      node.content,
      node.marks,
    );
    const tr = editor.state.tr.insert(info.pos + info.nodeSize, copy);
    editor.view.dispatch(tr);
    setMenuOpen(false);
  }

  function handleAddBelow(): void {
    if (!hovered) return;
    const blocks = getTopLevelBlocks(editor);
    const info = blocks[hovered.index];
    if (!info) return;
    const paragraphType = editor.state.schema.nodes['paragraph'];
    if (!paragraphType) return;
    const paragraph = paragraphType.create({
      blockId: createTempBlockId(),
    });
    const tr = editor.state.tr.insert(info.pos + info.nodeSize, paragraph);
    editor.view.dispatch(tr);
    editor.commands.focus(info.pos + info.nodeSize + 1);
    setMenuOpen(false);
  }

  function handleDelete(): void {
    if (!hovered) return;
    const blocks = getTopLevelBlocks(editor);
    const info = blocks[hovered.index];
    if (!info) return;
    if (blocks.length <= 1) {
      editor.chain().focus().clearContent().run();
    } else {
      const tr = editor.state.tr.delete(info.pos, info.pos + info.nodeSize);
      editor.view.dispatch(tr);
    }
    setMenuOpen(false);
    setHovered(null);
  }

  if (editor.isDestroyed || !editor.isInitialized || !editor.isEditable) {
    return null;
  }

  const totalBlocks = editor.state.doc.childCount;

  return (
    <>
      {dropIndicator && (
        <div
          aria-hidden="true"
          style={{ top: dropIndicator.top }}
          className="pointer-events-none absolute right-0 left-0 z-20 h-0.5 rounded-full bg-primary"
        />
      )}

      {hovered && (
        <div
          data-block-drag-handle
          style={{ top: hovered.top }}
          className="absolute left-0 z-20 flex items-center"
        >
          <button
            type="button"
            draggable
            aria-haspopup="menu"
            aria-expanded={menuOpen}
            aria-label={t('editor.blockHandle')}
            title={t('editor.blockHandle')}
            onDragStart={(e) => {
              e.dataTransfer.effectAllowed = 'move';
              e.dataTransfer.setData('text/plain', String(hovered.index));
              dropIndexRef.current = null;
              setDraggingIndex(hovered.index);
              setMenuOpen(false);
            }}
            onDragEnd={() => {
              dropIndexRef.current = null;
              setDraggingIndex(null);
              setDropIndicator(null);
            }}
            onClick={() => setMenuOpen((o) => !o)}
            className="flex h-6 w-6 cursor-grab items-center justify-center rounded-md text-muted/70 transition-colors hover:bg-ink/8 hover:text-ink active:cursor-grabbing"
          >
            <svg className="h-3.5 w-3.5" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true">
              <circle cx="5.5" cy="3.5" r="1.2" />
              <circle cx="10.5" cy="3.5" r="1.2" />
              <circle cx="5.5" cy="8" r="1.2" />
              <circle cx="10.5" cy="8" r="1.2" />
              <circle cx="5.5" cy="12.5" r="1.2" />
              <circle cx="10.5" cy="12.5" r="1.2" />
            </svg>
          </button>

          {menuOpen && (
            <div
              ref={menuRef}
              role="menu"
              onKeyDown={(event) => handleMenuKeyDown(event, menuRef, () => setMenuOpen(false))}
              className="menu-pop absolute top-7 left-0 z-30 w-44 rounded-xl border border-line-strong/35 bg-elevated p-1 shadow-xl backdrop-blur-md"
            >
              <button
                type="button"
                role="menuitem"
                disabled={hovered.index <= 0}
                onClick={() => {
                  moveTopLevelBlock(hovered.index, hovered.index - 1);
                  setMenuOpen(false);
                }}
                className="flex w-full cursor-pointer items-center rounded-lg px-2.5 py-1.5 text-left text-xs text-ink hover:bg-ink/6 disabled:opacity-40"
              >
                {t('editor.blockMoveUp')}
              </button>
              <button
                type="button"
                role="menuitem"
                disabled={hovered.index >= totalBlocks - 1}
                onClick={() => {
                  moveTopLevelBlock(hovered.index, hovered.index + 2);
                  setMenuOpen(false);
                }}
                className="flex w-full cursor-pointer items-center rounded-lg px-2.5 py-1.5 text-left text-xs text-ink hover:bg-ink/6 disabled:opacity-40"
              >
                {t('editor.blockMoveDown')}
              </button>
              <button
                type="button"
                role="menuitem"
                onClick={handleAddBelow}
                className="flex w-full cursor-pointer items-center rounded-lg px-2.5 py-1.5 text-left text-xs text-ink hover:bg-ink/6"
              >
                {t('editor.blockAddBelow')}
              </button>
              <button
                type="button"
                role="menuitem"
                onClick={handleDuplicate}
                className="flex w-full cursor-pointer items-center rounded-lg px-2.5 py-1.5 text-left text-xs text-ink hover:bg-ink/6"
              >
                {t('editor.blockDuplicate')}
              </button>
              <div className="my-1 h-px bg-ink/8" />
              <button
                type="button"
                role="menuitem"
                onClick={handleDelete}
                className="flex w-full cursor-pointer items-center rounded-lg px-2.5 py-1.5 text-left text-xs text-error hover:bg-error-soft"
              >
                {t('editor.blockDelete')}
              </button>
            </div>
          )}
        </div>
      )}
    </>
  );
}
