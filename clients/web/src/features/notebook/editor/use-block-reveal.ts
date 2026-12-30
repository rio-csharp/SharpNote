import type { Editor } from '@tiptap/react';
import { useCallback, useEffect, type RefObject } from 'react';
import type { BlockResponse } from '@core/blocks/block-api';
import { expandAllFoldedHeadings } from './heading-fold-extension';

export interface UseBlockRevealOptions {
  editor: Editor | null;
  editorContainerRef: RefObject<HTMLDivElement | null>;
  initialRevealBlockId: string | null;
  blocks: readonly BlockResponse[];
  onRevealHandled?: () => void;
}

export function useBlockReveal({
  editor,
  editorContainerRef,
  initialRevealBlockId,
  blocks,
  onRevealHandled,
}: UseBlockRevealOptions): (blockId: string) => boolean {
  const revealBlock = useCallback(
    (blockId: string): boolean => {
      if (!editor || editor.isDestroyed || !editor.isInitialized) {
        return false;
      }

      expandAllFoldedHeadings(editor);

      let targetPos: number | null = null;
      editor.state.doc.descendants((node, pos) => {
        if (targetPos !== null) {
          return false;
        }
        if ((node.attrs as { blockId?: unknown } | null)?.blockId === blockId) {
          targetPos = pos;
          return false;
        }
        return true;
      });

      const domNode = targetPos !== null ? editor.view.nodeDOM(targetPos) : null;
      const target =
        domNode instanceof Element
          ? domNode
          : (editorContainerRef.current?.querySelector(
              `[data-block-id="${CSS.escape(blockId)}"]`,
            ) ?? null);

      if (!target) {
        return false;
      }

      window.requestAnimationFrame(() => {
        target.scrollIntoView({ behavior: 'smooth', block: 'center' });
      });
      return true;
    },
    [editor, editorContainerRef],
  );

  useEffect(() => {
    if (!initialRevealBlockId || !editor || editor.isDestroyed) {
      return;
    }
    if (revealBlock(initialRevealBlockId)) {
      onRevealHandled?.();
    }
  }, [initialRevealBlockId, editor, blocks, revealBlock, onRevealHandled]);

  return revealBlock;
}
