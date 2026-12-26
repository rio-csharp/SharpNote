import type { Editor } from '@tiptap/react';
import { useEffect, useRef, useState } from 'react';
import type { TableColumnAlignment } from '@core/blocks/block-api';
import { useTranslator } from '@core/i18n/translator';
import { handleToolbarKeyDown } from '@core/ui/roving-focus';

export interface TableToolbarProps {
  editor: Editor;
}

function getActiveAlignment(editor: Editor): TableColumnAlignment {
  if (editor.isDestroyed) {
    return 'none';
  }
  const { $from } = editor.state.selection;
  for (let d = $from.depth; d > 0; d -= 1) {
    const node = $from.node(d);
    if (node.type.name === 'tableCell' || node.type.name === 'tableHeader') {
      const align: unknown = node.attrs?.['align'];
      if (align === 'left' || align === 'center' || align === 'right') {
        return align;
      }
      return 'none';
    }
  }
  return 'none';
}

export function TableToolbar({ editor }: TableToolbarProps) {
  const t = useTranslator();
  const toolbarRef = useRef<HTMLDivElement>(null);
  const [activeAlign, setActiveAlign] = useState<TableColumnAlignment>(() =>
    getActiveAlignment(editor),
  );

  useEffect(() => {
    const sync = () => setActiveAlign(getActiveAlignment(editor));
    sync();
    editor.on('selectionUpdate', sync);
    editor.on('transaction', sync);
    return () => {
      editor.off('selectionUpdate', sync);
      editor.off('transaction', sync);
    };
  }, [editor]);

  function setColumnAlignment(align: TableColumnAlignment): void {
    const { state, view } = editor;
    const { $from } = state.selection;
    let tableDepth = -1;
    let rowDepth = -1;
    let cellDepth = -1;

    for (let d = $from.depth; d > 0; d -= 1) {
      const name = $from.node(d).type.name;
      if (cellDepth === -1 && (name === 'tableCell' || name === 'tableHeader')) {
        cellDepth = d;
      } else if (rowDepth === -1 && name === 'tableRow') {
        rowDepth = d;
      } else if (tableDepth === -1 && name === 'table') {
        tableDepth = d;
        break;
      }
    }

    if (tableDepth === -1 || rowDepth === -1 || cellDepth === -1) {
      editor.chain().focus().setCellAttribute('align', align).run();
      return;
    }

    const colIndex = $from.index(rowDepth);
    const tableNode = $from.node(tableDepth);
    const tableStart = $from.start(tableDepth);
    const tr = state.tr;
    let rowPos = tableStart;

    for (let r = 0; r < tableNode.childCount; r += 1) {
      const rowNode = tableNode.child(r);
      let cellPos = rowPos + 1;
      for (let c = 0; c < rowNode.childCount; c += 1) {
        const cellNode = rowNode.child(c);
        if (c === colIndex) {
          tr.setNodeMarkup(cellPos, undefined, {
            ...cellNode.attrs,
            align,
          });
          break;
        }
        cellPos += cellNode.nodeSize;
      }
      rowPos += rowNode.nodeSize;
    }

    view.dispatch(tr);
    editor.commands.focus();
  }

  const btnClass = (active = false) =>
    `inline-flex h-7 min-w-7 cursor-pointer items-center justify-center rounded-lg px-1.5 text-xs font-medium transition-colors ${
      active ? 'bg-primary/18 text-primary' : 'text-ink hover:bg-ink/8'
    }`;

  return (
    <div
      ref={toolbarRef}
      role="toolbar"
      aria-label={t('editor.tableToolbar')}
      onKeyDown={(event) =>
        handleToolbarKeyDown(event, toolbarRef, () => {
          editor.commands.focus();
        })
      }
      className="mb-3 flex flex-wrap items-center gap-1 rounded-xl border border-line-strong/30 bg-card/85 px-2 py-1.5 text-xs"
    >
      <div
        role="group"
        aria-label={t('editor.tableStructureGroup')}
        className="flex flex-wrap items-center gap-1"
      >
        <button
          type="button"
          className={btnClass()}
          onClick={() => editor.chain().focus().addRowAfter().run()}
        >
          + {t('editor.tableAddRow')}
        </button>
        <button
          type="button"
          className={btnClass()}
          onClick={() => editor.chain().focus().deleteRow().run()}
        >
          - {t('editor.tableDeleteRow')}
        </button>
        <button
          type="button"
          className={btnClass()}
          onClick={() => editor.chain().focus().addColumnAfter().run()}
        >
          + {t('editor.tableAddCol')}
        </button>
        <button
          type="button"
          className={btnClass()}
          onClick={() => editor.chain().focus().deleteColumn().run()}
        >
          - {t('editor.tableDeleteCol')}
        </button>
      </div>
      <span role="separator" aria-orientation="vertical" className="mx-1 h-4 w-px bg-ink/12" />
      <div
        role="group"
        aria-label={t('editor.tableAlignGroup')}
        className="flex items-center gap-1"
      >
        <button
          type="button"
          className={btnClass(activeAlign === 'left')}
          aria-pressed={activeAlign === 'left'}
          onClick={() => setColumnAlignment('left')}
          aria-label={t('editor.tableAlignLeft')}
          title={t('editor.tableAlignLeft')}
        >
          <span aria-hidden="true">L</span>
        </button>
        <button
          type="button"
          className={btnClass(activeAlign === 'center')}
          aria-pressed={activeAlign === 'center'}
          onClick={() => setColumnAlignment('center')}
          aria-label={t('editor.tableAlignCenter')}
          title={t('editor.tableAlignCenter')}
        >
          <span aria-hidden="true">C</span>
        </button>
        <button
          type="button"
          className={btnClass(activeAlign === 'right')}
          aria-pressed={activeAlign === 'right'}
          onClick={() => setColumnAlignment('right')}
          aria-label={t('editor.tableAlignRight')}
          title={t('editor.tableAlignRight')}
        >
          <span aria-hidden="true">R</span>
        </button>
      </div>
      <span role="separator" aria-orientation="vertical" className="mx-1 h-4 w-px bg-ink/12" />
      <button
        type="button"
        className="inline-flex h-7 cursor-pointer items-center rounded-lg px-2 text-xs text-error hover:bg-error-soft"
        onClick={() => editor.chain().focus().deleteTable().run()}
      >
        {t('editor.tableDelete')}
      </button>
    </div>
  );
}
