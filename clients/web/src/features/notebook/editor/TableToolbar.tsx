import type { Editor } from '@tiptap/react';
import type { TableColumnAlignment } from '@core/blocks/block-api';
import { useTranslator } from '@core/i18n/translator';

export interface TableToolbarProps {
  editor: Editor;
}

export function TableToolbar({ editor }: TableToolbarProps) {
  const t = useTranslator();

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

  const btnClass =
    'inline-flex h-7 min-w-7 cursor-pointer items-center justify-center rounded-lg px-1.5 text-xs font-medium text-ink transition-colors hover:bg-ink/8';

  return (
    <div className="mb-3 flex flex-wrap items-center gap-1 rounded-xl border border-line-strong/30 bg-card/85 px-2 py-1.5 text-xs">
      <button
        type="button"
        className={btnClass}
        onClick={() => editor.chain().focus().addRowAfter().run()}
      >
        + {t('editor.tableAddRow')}
      </button>
      <button
        type="button"
        className={btnClass}
        onClick={() => editor.chain().focus().deleteRow().run()}
      >
        - {t('editor.tableDeleteRow')}
      </button>
      <button
        type="button"
        className={btnClass}
        onClick={() => editor.chain().focus().addColumnAfter().run()}
      >
        + {t('editor.tableAddCol')}
      </button>
      <button
        type="button"
        className={btnClass}
        onClick={() => editor.chain().focus().deleteColumn().run()}
      >
        - {t('editor.tableDeleteCol')}
      </button>
      <span className="mx-1 h-4 w-px bg-ink/12" />
      <button
        type="button"
        className={btnClass}
        onClick={() => setColumnAlignment('left')}
        aria-label={t('editor.tableAlignLeft')}
        title={t('editor.tableAlignLeft')}
      >
        <span aria-hidden="true">L</span>
      </button>
      <button
        type="button"
        className={btnClass}
        onClick={() => setColumnAlignment('center')}
        aria-label={t('editor.tableAlignCenter')}
        title={t('editor.tableAlignCenter')}
      >
        <span aria-hidden="true">C</span>
      </button>
      <button
        type="button"
        className={btnClass}
        onClick={() => setColumnAlignment('right')}
        aria-label={t('editor.tableAlignRight')}
        title={t('editor.tableAlignRight')}
      >
        <span aria-hidden="true">R</span>
      </button>
      <span className="mx-1 h-4 w-px bg-ink/12" />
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
