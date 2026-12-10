import type { Editor } from '@tiptap/react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { createTempBlockId } from './block-adapter';

interface HoveredBlock {
  index: number;
  pos: number;
  nodeSize: number;
  top: number;
}

interface DropIndicator {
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

export function BlockDragHandle({ editor, containerRef }: BlockDragHandleProps) {
  const t = useTranslator();
  const [hovered, setHovered] = useState<HoveredBlock | null>(null);
  const [menuOpen, setMenuOpen] = useState(false);
  const [draggingIndex, setDraggingIndex] = useState<number | null>(null);
  const [dropIndicator, setDropIndicator] = useState<DropIndicator | null>(null);
  const dropIndexRef = useRef<number | null>(null);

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

  useEffect(() => {
    if (!menuOpen) {
      return;
    }
    const onDocClick = (event: MouseEvent) => {
      if (event.target instanceof Element && !event.target.closest('[data-block-drag-handle]')) {
        setMenuOpen(false);
      }
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setMenuOpen(false);
      }
    };
    document.addEventListener('click', onDocClick);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('click', onDocClick);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [menuOpen]);

  useEffect(() => {
    const container = containerRef.current;
    if (!container || editor.isDestroyed || !editor.isInitialized || !editor.isEditable) {
      return;
    }

    const onMouseMove = (event: MouseEvent) => {
      if (menuOpen || draggingIndex !== null || editor.isDestroyed || !editor.isInitialized) {
        return;
      }
      const pmDom = editor.view.dom;
      const children = Array.from(pmDom.children);
      const containerRect = container.getBoundingClientRect();

      for (let i = 0; i < children.length; i += 1) {
        const el = children[i];
        if (!el) continue;
        const rect = el.getBoundingClientRect();
        if (event.clientY >= rect.top - 4 && event.clientY <= rect.bottom + 4) {
          const blocks = getTopLevelBlocks(editor);
          const info = blocks[i];
          if (info) {
            setHovered({
              index: info.index,
              pos: info.pos,
              nodeSize: info.nodeSize,
              top: rect.top - containerRect.top + 3,
            });
          }
          return;
        }
      }
    };

    const onMouseLeave = () => {
      if (!menuOpen && draggingIndex === null) {
        setHovered(null);
      }
    };

    container.addEventListener('mousemove', onMouseMove);
    container.addEventListener('mouseleave', onMouseLeave);
    return () => {
      container.removeEventListener('mousemove', onMouseMove);
      container.removeEventListener('mouseleave', onMouseLeave);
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
      const containerRect = container.getBoundingClientRect();
      const children = Array.from(editor.view.dom.children);
      for (let i = 0; i < children.length; i += 1) {
        const el = children[i];
        if (!el) continue;
        const rect = el.getBoundingClientRect();
        if (event.clientY < rect.top + rect.height / 2) {
          dropIndexRef.current = i;
          setDropIndicator({ index: i, top: rect.top - containerRect.top - 2 });
          return;
        }
      }
      const last = children[children.length - 1];
      const bottomTop = last ? last.getBoundingClientRect().bottom - containerRect.top + 2 : 0;
      dropIndexRef.current = children.length;
      setDropIndicator({ index: children.length, top: bottomTop });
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
              role="menu"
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
