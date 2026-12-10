import type { Editor } from '@tiptap/react';
import { useEffect, useState } from 'react';
import type { PaletteColor, TableColumnAlignment } from '@core/blocks/block-api';
import { useTranslator } from '@core/i18n/translator';
import { PALETTE_COLORS } from './custom-marks';

interface BubblePos {
  top: number;
  left: number;
}

export interface FormattingBubbleMenuProps {
  editor: Editor;
  containerRef: React.RefObject<HTMLDivElement | null>;
}

const COLOR_DOT: Record<PaletteColor, string> = {
  primary: 'bg-primary',
  info: 'bg-sky-500',
  success: 'bg-emerald-500',
  warning: 'bg-amber-500',
  danger: 'bg-rose-500',
  muted: 'bg-slate-400',
};

export function FormattingBubbleMenu({ editor, containerRef }: FormattingBubbleMenuProps) {
  const t = useTranslator();
  const [pos, setPos] = useState<BubblePos | null>(null);
  const [inTable, setInTable] = useState(false);
  const [subPanel, setSubPanel] = useState<'none' | 'link' | 'color' | 'highlight' | 'fn'>('none');
  const [inputDraft, setInputDraft] = useState('');
  const [, setTick] = useState(0);

  useEffect(() => {
    const sync = () => {
      if (editor.isDestroyed || !editor.isInitialized || !editor.isEditable) {
        setPos(null);
        setInTable(false);
        return;
      }

      setInTable(editor.isActive('table'));
      setTick((n) => n + 1);

      const { from, to, empty } = editor.state.selection;
      if (empty || editor.isActive('codeBlock')) {
        setPos(null);
        setSubPanel('none');
        return;
      }

      const container = containerRef.current;
      if (!container) {
        return;
      }
      const rect = container.getBoundingClientRect();
      const start = editor.view.coordsAtPos(from);
      const end = editor.view.coordsAtPos(to);
      const centerX = (start.left + end.right) / 2 - rect.left;

      setPos({
        top: Math.max(0, start.top - rect.top - 48),
        left: Math.max(0, Math.min(centerX - 180, Math.max(0, rect.width - 380))),
      });
    };

    editor.on('selectionUpdate', sync);
    editor.on('transaction', sync);
    return () => {
      editor.off('selectionUpdate', sync);
      editor.off('transaction', sync);
    };
  }, [editor, containerRef]);

  function applyLink(): void {
    const trimmed = inputDraft.trim();
    if (!trimmed) {
      editor.chain().focus().unsetLink().run();
    } else {
      const normalized = /^(https?:\/\/|mailto:|#)/i.test(trimmed)
        ? trimmed
        : `https://${trimmed}`;
      editor.chain().focus().extendMarkRange('link').setLink({ href: normalized }).run();
    }
    setSubPanel('none');
  }

  function applyFootnoteRef(): void {
    const trimmed = inputDraft.trim().replace(/[^a-zA-Z0-9_-]/g, '');
    if (!trimmed) {
      editor.chain().focus().unsetMark('footnoteRef').run();
    } else {
      editor.chain().focus().setMark('footnoteRef', { id: trimmed }).run();
    }
    setSubPanel('none');
  }

  function insertInlineMathFromSelection(): void {
    const { from, to } = editor.state.selection;
    const selected = editor.state.doc.textBetween(from, to, ' ').trim();
    editor
      .chain()
      .focus()
      .deleteRange({ from, to })
      .insertContent({ type: 'inlineMath', attrs: { expression: selected || 'x^2' } })
      .run();
  }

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

  const btnClass = (active: boolean) =>
    `inline-flex h-7 min-w-7 cursor-pointer items-center justify-center rounded-lg px-1.5 text-xs font-medium transition-colors ${
      active ? 'bg-primary/18 text-primary' : 'text-ink hover:bg-ink/8'
    }`;

  return (
    <>
      {inTable && editor.isEditable && (
        <div className="mb-3 flex flex-wrap items-center gap-1 rounded-xl border border-line-strong/30 bg-card/85 px-2 py-1.5 text-xs">
          <button
            type="button"
            className={btnClass(false)}
            onClick={() => editor.chain().focus().addRowAfter().run()}
          >
            + {t('editor.tableAddRow')}
          </button>
          <button
            type="button"
            className={btnClass(false)}
            onClick={() => editor.chain().focus().deleteRow().run()}
          >
            - {t('editor.tableDeleteRow')}
          </button>
          <button
            type="button"
            className={btnClass(false)}
            onClick={() => editor.chain().focus().addColumnAfter().run()}
          >
            + {t('editor.tableAddCol')}
          </button>
          <button
            type="button"
            className={btnClass(false)}
            onClick={() => editor.chain().focus().deleteColumn().run()}
          >
            - {t('editor.tableDeleteCol')}
          </button>
          <span className="mx-1 h-4 w-px bg-ink/12" />
          <button
            type="button"
            className={btnClass(false)}
            onClick={() => setColumnAlignment('left')}
            title={t('editor.tableAlignLeft')}
          >
            L
          </button>
          <button
            type="button"
            className={btnClass(false)}
            onClick={() => setColumnAlignment('center')}
            title={t('editor.tableAlignCenter')}
          >
            C
          </button>
          <button
            type="button"
            className={btnClass(false)}
            onClick={() => setColumnAlignment('right')}
            title={t('editor.tableAlignRight')}
          >
            R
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
      )}

      {pos && (
        <div
          style={{ top: pos.top, left: pos.left }}
          onMouseDown={(e) => {
            if (!(e.target instanceof HTMLInputElement)) {
              e.preventDefault();
            }
          }}
          className="menu-pop absolute z-30 flex flex-col gap-1.5 rounded-2xl border border-line-strong/35 bg-elevated p-1.5 shadow-xl backdrop-blur-md"
        >
          <div className="flex flex-wrap items-center gap-0.5">
            <button
              type="button"
              title={t('editor.markBold')}
              className={btnClass(editor.isActive('bold'))}
              onClick={() => editor.chain().focus().toggleBold().run()}
            >
              <strong>B</strong>
            </button>
            <button
              type="button"
              title={t('editor.markItalic')}
              className={btnClass(editor.isActive('italic'))}
              onClick={() => editor.chain().focus().toggleItalic().run()}
            >
              <em>I</em>
            </button>
            <button
              type="button"
              title={t('editor.markUnderline')}
              className={btnClass(editor.isActive('underline'))}
              onClick={() => editor.chain().focus().toggleUnderline().run()}
            >
              <span className="underline">U</span>
            </button>
            <button
              type="button"
              title={t('editor.markStrike')}
              className={btnClass(editor.isActive('strike'))}
              onClick={() => editor.chain().focus().toggleStrike().run()}
            >
              <span className="line-through">S</span>
            </button>
            <button
              type="button"
              title={t('editor.markCode')}
              className={btnClass(editor.isActive('code'))}
              onClick={() => editor.chain().focus().toggleCode().run()}
            >
              <code>&lt;/&gt;</code>
            </button>
            <button
              type="button"
              title={t('editor.markKbd')}
              className={btnClass(editor.isActive('kbd'))}
              onClick={() => editor.chain().focus().toggleMark('kbd').run()}
            >
              Kbd
            </button>
            <button
              type="button"
              title={t('editor.markSup')}
              className={btnClass(editor.isActive('superscript'))}
              onClick={() => editor.chain().focus().toggleSuperscript().run()}
            >
              x<sup>2</sup>
            </button>
            <button
              type="button"
              title={t('editor.markSub')}
              className={btnClass(editor.isActive('subscript'))}
              onClick={() => editor.chain().focus().toggleSubscript().run()}
            >
              x<sub>2</sub>
            </button>
            <button
              type="button"
              title={t('editor.markMath')}
              className={btnClass(false)}
              onClick={insertInlineMathFromSelection}
            >
              ∑
            </button>
            <button
              type="button"
              title={t('editor.markLink')}
              className={btnClass(editor.isActive('link') || subPanel === 'link')}
              onClick={() => {
                const attrs = editor.getAttributes('link') as { href?: string };
                setInputDraft(attrs.href ?? '');
                setSubPanel((p) => (p === 'link' ? 'none' : 'link'));
              }}
            >
              🔗
            </button>
            <button
              type="button"
              title={t('editor.markColor')}
              className={btnClass(editor.isActive('textColor') || subPanel === 'color')}
              onClick={() => setSubPanel((p) => (p === 'color' ? 'none' : 'color'))}
            >
              A
            </button>
            <button
              type="button"
              title={t('editor.markHighlight')}
              className={btnClass(editor.isActive('textHighlight') || subPanel === 'highlight')}
              onClick={() => setSubPanel((p) => (p === 'highlight' ? 'none' : 'highlight'))}
            >
              <span className="rounded bg-amber-300/50 px-1">H</span>
            </button>
            <button
              type="button"
              title={t('editor.markFootnoteRef')}
              className={btnClass(editor.isActive('footnoteRef') || subPanel === 'fn')}
              onClick={() => {
                const attrs = editor.getAttributes('footnoteRef') as { id?: string };
                setInputDraft(attrs.id ?? '1');
                setSubPanel((p) => (p === 'fn' ? 'none' : 'fn'));
              }}
            >
              [^]
            </button>
          </div>

          {subPanel === 'link' && (
            <div className="flex items-center gap-1.5 border-t border-ink/8 pt-1.5">
              <input
                type="url"
                value={inputDraft}
                onChange={(e) => setInputDraft(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter') {
                    e.preventDefault();
                    applyLink();
                  }
                }}
                placeholder={t('editor.linkPrompt')}
                className="h-7 flex-1 rounded-lg border border-ink/14 bg-surface-soft px-2 text-xs text-ink outline-none focus:border-primary"
              />
              <button type="button" className="btn btn--filled h-7 px-2 text-xs" onClick={applyLink}>
                {t('notebooks.confirm')}
              </button>
            </div>
          )}

          {subPanel === 'fn' && (
            <div className="flex items-center gap-1.5 border-t border-ink/8 pt-1.5">
              <input
                type="text"
                value={inputDraft}
                onChange={(e) => setInputDraft(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter') {
                    e.preventDefault();
                    applyFootnoteRef();
                  }
                }}
                placeholder={t('editor.footnoteRefPrompt')}
                className="h-7 flex-1 rounded-lg border border-ink/14 bg-surface-soft px-2 text-xs text-ink outline-none focus:border-primary"
              />
              <button
                type="button"
                className="btn btn--filled h-7 px-2 text-xs"
                onClick={applyFootnoteRef}
              >
                {t('notebooks.confirm')}
              </button>
            </div>
          )}

          {(subPanel === 'color' || subPanel === 'highlight') && (
            <div className="flex items-center gap-1.5 border-t border-ink/8 pt-1.5">
              <button
                type="button"
                className="cursor-pointer rounded-md px-1.5 py-0.5 text-xs text-muted hover:bg-ink/8 hover:text-ink"
                onClick={() => {
                  editor
                    .chain()
                    .focus()
                    .unsetMark(subPanel === 'color' ? 'textColor' : 'textHighlight')
                    .run();
                  setSubPanel('none');
                }}
              >
                {t('editor.colorDefault')}
              </button>
              {PALETTE_COLORS.map((name) => (
                <button
                  key={name}
                  type="button"
                  aria-label={name}
                  onClick={() => {
                    editor
                      .chain()
                      .focus()
                      .setMark(subPanel === 'color' ? 'textColor' : 'textHighlight', { name })
                      .run();
                    setSubPanel('none');
                  }}
                  className={`h-5 w-5 cursor-pointer rounded-full border border-ink/20 ${COLOR_DOT[name]}`}
                />
              ))}
            </div>
          )}
        </div>
      )}
    </>
  );
}
