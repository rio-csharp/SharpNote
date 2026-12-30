import type { Editor } from '@tiptap/react';
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { useTranslator, type MessageKey } from '@core/i18n/translator';
import { handleToolbarKeyDown } from '@core/ui/roving-focus';
import {
  AudioSubPanel,
  ColorPaletteSubPanel,
  LinkSubPanel,
} from './FormattingBubbleSubPanels';
import { TableToolbar } from './TableToolbar';
import { useEditorMediaUpload } from './use-editor-media-upload';

interface BubblePos {
  top: number;
  left: number;
}

export interface FormattingBubbleMenuProps {
  editor: Editor;
  containerRef: React.RefObject<HTMLDivElement | null>;
}

interface TextMarkButtonConfig {
  id: string;
  labelKey: MessageKey;
  markName: string;
  toggle: (editor: Editor) => void;
  content: ReactNode;
}

const TEXT_MARK_BUTTONS: readonly TextMarkButtonConfig[] = [
  {
    id: 'bold',
    labelKey: 'editor.markBold',
    markName: 'bold',
    toggle: (ed) => ed.chain().focus().toggleBold().run(),
    content: <strong aria-hidden="true">B</strong>,
  },
  {
    id: 'italic',
    labelKey: 'editor.markItalic',
    markName: 'italic',
    toggle: (ed) => ed.chain().focus().toggleItalic().run(),
    content: <em aria-hidden="true">I</em>,
  },
  {
    id: 'underline',
    labelKey: 'editor.markUnderline',
    markName: 'underline',
    toggle: (ed) => ed.chain().focus().toggleUnderline().run(),
    content: (
      <span className="underline" aria-hidden="true">
        U
      </span>
    ),
  },
  {
    id: 'strike',
    labelKey: 'editor.markStrike',
    markName: 'strike',
    toggle: (ed) => ed.chain().focus().toggleStrike().run(),
    content: (
      <span className="line-through" aria-hidden="true">
        S
      </span>
    ),
  },
  {
    id: 'code',
    labelKey: 'editor.markCode',
    markName: 'code',
    toggle: (ed) => ed.chain().focus().toggleCode().run(),
    content: <code aria-hidden="true">&lt;/&gt;</code>,
  },
  {
    id: 'kbd',
    labelKey: 'editor.markKbd',
    markName: 'kbd',
    toggle: (ed) => ed.chain().focus().toggleMark('kbd').run(),
    content: <span aria-hidden="true">Kbd</span>,
  },
  {
    id: 'superscript',
    labelKey: 'editor.markSup',
    markName: 'superscript',
    toggle: (ed) => ed.chain().focus().toggleSuperscript().run(),
    content: (
      <span aria-hidden="true">
        x<sup>2</sup>
      </span>
    ),
  },
  {
    id: 'subscript',
    labelKey: 'editor.markSub',
    markName: 'subscript',
    toggle: (ed) => ed.chain().focus().toggleSubscript().run(),
    content: (
      <span aria-hidden="true">
        x<sub>2</sub>
      </span>
    ),
  },
];

export function FormattingBubbleMenu({ editor, containerRef }: FormattingBubbleMenuProps) {
  const t = useTranslator();
  const [pos, setPos] = useState<BubblePos | null>(null);
  const [inTable, setInTable] = useState(false);
  const [subPanel, setSubPanel] = useState<'none' | 'link' | 'color' | 'highlight' | 'fn' | 'audio'>(
    'none',
  );
  const [inputDraft, setInputDraft] = useState('');
  const toolbarRef = useRef<HTMLDivElement>(null);
  const subPanelInputRef = useRef<HTMLInputElement>(null);
  const {
    inputRef: audioFileInputRef,
    uploading: audioUploading,
    error: audioUploadError,
    clearError: clearAudioUploadError,
    upload: uploadAudio,
  } = useEditorMediaUpload({ editor, kind: 'audio' });

  useEffect(() => {
    if (subPanel === 'link' || subPanel === 'fn' || subPanel === 'audio') {
      subPanelInputRef.current?.focus();
    }
  }, [subPanel]);

  useEffect(() => {
    const sync = () => {
      if (editor.isDestroyed || !editor.isInitialized || !editor.isEditable) {
        setPos(null);
        setInTable(false);
        return;
      }

      setInTable(editor.isActive('table'));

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

    editor.on('transaction', sync);
    return () => {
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

  function applyAudioMark(hrefOverride?: string, targetRange?: { from: number; to: number }): void {
    if (editor.isDestroyed || !editor.isEditable) {
      return;
    }
    const trimmed = (hrefOverride ?? inputDraft).trim();
    const chain = editor.chain().focus();
    if (targetRange) {
      const maxPos = editor.state.doc.content.size;
      const from = Math.max(0, Math.min(targetRange.from, maxPos));
      const to = Math.max(from, Math.min(targetRange.to, maxPos));
      chain.setTextSelection({ from, to });
    }
    if (!trimmed) {
      chain.extendMarkRange('audioMark').unsetMark('audioMark').run();
    } else {
      chain.extendMarkRange('audioMark').setMark('audioMark', { href: trimmed }).run();
    }
    clearAudioUploadError();
    setSubPanel('none');
  }

  function handleAudioFileSelected(file: File | undefined): void {
    if (!file || editor.isDestroyed || !editor.isEditable) {
      return;
    }
    const docBeforeUpload = editor.state.doc;
    const { from, to } = editor.state.selection;
    const capturedRange = { from, to };
    void uploadAudio(file, (uploaded) => {
      if (!editor.state.doc.eq(docBeforeUpload)) {
        return;
      }
      setInputDraft(uploaded.url);
      applyAudioMark(uploaded.url, capturedRange);
    });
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

  const btnClass = (active: boolean) =>
    `inline-flex h-7 min-w-7 cursor-pointer items-center justify-center rounded-lg px-1.5 text-xs font-medium transition-colors ${
      active ? 'bg-primary/18 text-primary' : 'text-ink hover:bg-ink/8'
    }`;

  return (
    <>
      {inTable && editor.isEditable && <TableToolbar editor={editor} />}

      {pos && (
        <div
          ref={toolbarRef}
          role="toolbar"
          aria-label={t('editor.formattingToolbar')}
          style={{ top: pos.top, left: pos.left }}
          onMouseDown={(e) => {
            if (!(e.target instanceof HTMLInputElement)) {
              e.preventDefault();
            }
          }}
          onKeyDown={(e) =>
            handleToolbarKeyDown(e, toolbarRef, () => {
              if (subPanel !== 'none') {
                setSubPanel('none');
              }
              editor.commands.focus();
            })
          }
          className="menu-pop absolute z-30 flex flex-col gap-1.5 rounded-2xl border border-line-strong/35 bg-elevated p-1.5 shadow-xl backdrop-blur-md"
        >
          <div className="flex flex-wrap items-center gap-0.5">
            <div
              role="group"
              aria-label={t('editor.formattingTextGroup')}
              className="flex flex-wrap items-center gap-0.5"
            >
              {TEXT_MARK_BUTTONS.map((btn) => {
                const label = t(btn.labelKey);
                const active = editor.isActive(btn.markName);
                return (
                  <button
                    key={btn.id}
                    type="button"
                    aria-label={label}
                    aria-pressed={active}
                    title={label}
                    className={btnClass(active)}
                    onClick={() => btn.toggle(editor)}
                  >
                    {btn.content}
                  </button>
                );
              })}
            </div>
            <span
              role="separator"
              aria-orientation="vertical"
              className="mx-0.5 h-4 w-px bg-ink/12"
            />
            <div
              role="group"
              aria-label={t('editor.formattingInsertGroup')}
              className="flex flex-wrap items-center gap-0.5"
            >
              <button
                type="button"
                aria-label={t('editor.markMath')}
                title={t('editor.markMath')}
                className={btnClass(false)}
                onClick={insertInlineMathFromSelection}
              >
                <span aria-hidden="true">∑</span>
              </button>
              <button
                type="button"
                aria-label={t('editor.markLink')}
                aria-pressed={editor.isActive('link') || subPanel === 'link'}
                aria-expanded={subPanel === 'link'}
                title={t('editor.markLink')}
                className={btnClass(editor.isActive('link') || subPanel === 'link')}
                onClick={() => {
                  const attrs = editor.getAttributes('link') as { href?: string };
                  setInputDraft(attrs.href ?? '');
                  setSubPanel((p) => (p === 'link' ? 'none' : 'link'));
                }}
              >
                <span aria-hidden="true">🔗</span>
              </button>
              <button
                type="button"
                aria-label={t('editor.markColor')}
                aria-pressed={editor.isActive('textColor') || subPanel === 'color'}
                aria-expanded={subPanel === 'color'}
                title={t('editor.markColor')}
                className={btnClass(editor.isActive('textColor') || subPanel === 'color')}
                onClick={() => setSubPanel((p) => (p === 'color' ? 'none' : 'color'))}
              >
                <span aria-hidden="true">A</span>
              </button>
              <button
                type="button"
                aria-label={t('editor.markHighlight')}
                aria-pressed={editor.isActive('textHighlight') || subPanel === 'highlight'}
                aria-expanded={subPanel === 'highlight'}
                title={t('editor.markHighlight')}
                className={btnClass(editor.isActive('textHighlight') || subPanel === 'highlight')}
                onClick={() => setSubPanel((p) => (p === 'highlight' ? 'none' : 'highlight'))}
              >
                <span className="rounded bg-warning/35 px-1" aria-hidden="true">
                  H
                </span>
              </button>
              <button
                type="button"
                aria-label={t('editor.markFootnoteRef')}
                aria-pressed={editor.isActive('footnoteRef') || subPanel === 'fn'}
                aria-expanded={subPanel === 'fn'}
                title={t('editor.markFootnoteRef')}
                className={btnClass(editor.isActive('footnoteRef') || subPanel === 'fn')}
                onClick={() => {
                  const attrs = editor.getAttributes('footnoteRef') as { id?: string };
                  setInputDraft(attrs.id ?? '1');
                  setSubPanel((p) => (p === 'fn' ? 'none' : 'fn'));
                }}
              >
                <span aria-hidden="true">[^]</span>
              </button>
              <button
                type="button"
                aria-label={t('editor.markPronunciation')}
                aria-pressed={editor.isActive('wordPronunciation')}
                title={t('editor.markPronunciation')}
                className={btnClass(editor.isActive('wordPronunciation'))}
                onClick={() => editor.chain().focus().toggleMark('wordPronunciation').run()}
              >
                <span aria-hidden="true">Aa🔊</span>
              </button>
              <button
                type="button"
                aria-label={t('editor.markAudio')}
                aria-pressed={editor.isActive('audioMark') || subPanel === 'audio'}
                aria-expanded={subPanel === 'audio'}
                title={t('editor.markAudio')}
                className={btnClass(editor.isActive('audioMark') || subPanel === 'audio')}
                onClick={() => {
                  const attrs = editor.getAttributes('audioMark') as { href?: string };
                  setInputDraft(attrs.href ?? '');
                  clearAudioUploadError();
                  setSubPanel((p) => (p === 'audio' ? 'none' : 'audio'));
                }}
              >
                <span aria-hidden="true">♪</span>
              </button>
            </div>
          </div>

          {subPanel === 'link' && (
            <LinkSubPanel
              inputRef={subPanelInputRef}
              type="url"
              value={inputDraft}
              placeholder={t('editor.linkPrompt')}
              onChange={setInputDraft}
              onApply={applyLink}
            />
          )}

          {subPanel === 'fn' && (
            <LinkSubPanel
              inputRef={subPanelInputRef}
              type="text"
              value={inputDraft}
              placeholder={t('editor.footnoteRefPrompt')}
              onChange={setInputDraft}
              onApply={applyFootnoteRef}
            />
          )}

          {subPanel === 'audio' && (
            <AudioSubPanel
              inputRef={subPanelInputRef}
              fileInputRef={audioFileInputRef}
              value={inputDraft}
              uploading={audioUploading}
              error={audioUploadError}
              onChange={setInputDraft}
              onFileSelected={handleAudioFileSelected}
              onApply={() => applyAudioMark()}
            />
          )}

          {(subPanel === 'color' || subPanel === 'highlight') && (
            <ColorPaletteSubPanel
              kind={subPanel}
              onReset={() => {
                editor
                  .chain()
                  .focus()
                  .unsetMark(subPanel === 'color' ? 'textColor' : 'textHighlight')
                  .run();
                setSubPanel('none');
              }}
              onSelect={(name) => {
                editor
                  .chain()
                  .focus()
                  .setMark(subPanel === 'color' ? 'textColor' : 'textHighlight', { name })
                  .run();
                setSubPanel('none');
              }}
            />
          )}
        </div>
      )}
    </>
  );
}
