import type { Editor } from '@tiptap/react';
import { useEffect, useRef, useState } from 'react';
import type { PaletteColor } from '@core/blocks/block-api';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { mediaApi } from '@core/media/media-api';
import { useEditorActiveUpload, useEditorNotebookId } from '@core/media/use-media-url';
import { handleToolbarKeyDown } from '@core/ui/roving-focus';
import { PALETTE_COLORS } from './custom-marks';
import { TableToolbar } from './TableToolbar';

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
  info: 'bg-info',
  success: 'bg-success',
  warning: 'bg-warning',
  danger: 'bg-error',
  muted: 'bg-muted',
};

export function FormattingBubbleMenu({ editor, containerRef }: FormattingBubbleMenuProps) {
  const t = useTranslator();
  const [pos, setPos] = useState<BubblePos | null>(null);
  const [inTable, setInTable] = useState(false);
  const [subPanel, setSubPanel] = useState<'none' | 'link' | 'color' | 'highlight' | 'fn' | 'audio'>('none');
  const [inputDraft, setInputDraft] = useState('');
  const [audioUploading, setAudioUploading] = useState(false);
  const [audioUploadError, setAudioUploadError] = useState<string | null>(null);
  const toolbarRef = useRef<HTMLDivElement>(null);
  const subPanelInputRef = useRef<HTMLInputElement>(null);
  const audioFileInputRef = useRef<HTMLInputElement>(null);
  const mountedRef = useRef(true);
  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  useEffect(() => {
    if (subPanel === 'link' || subPanel === 'fn' || subPanel === 'audio') {
      subPanelInputRef.current?.focus();
    }
  }, [subPanel]);
  const notebookId = useEditorNotebookId();
  useEditorActiveUpload(audioUploading);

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
    setAudioUploadError(null);
    setSubPanel('none');
  }

  async function handleAudioFileUpload(file: File | undefined): Promise<void> {
    if (!file || editor.isDestroyed || !editor.isEditable) {
      return;
    }
    const docBeforeUpload = editor.state.doc;
    const { from, to } = editor.state.selection;
    const capturedRange = { from, to };
    setAudioUploading(true);
    setAudioUploadError(null);
    try {
      const uploaded = await mediaApi.upload(file, 'audio', notebookId);
      if (
        !mountedRef.current ||
        editor.isDestroyed ||
        !editor.isEditable ||
        !editor.state.doc.eq(docBeforeUpload)
      ) {
        return;
      }
      setInputDraft(uploaded.url);
      applyAudioMark(uploaded.url, capturedRange);
    } catch (error) {
      if (mountedRef.current) {
        setAudioUploadError(describeProblem(error, t).message);
      }
    } finally {
      if (mountedRef.current) {
        setAudioUploading(false);
      }
      if (audioFileInputRef.current) {
        audioFileInputRef.current.value = '';
      }
    }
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
            <button
              type="button"
              aria-label={t('editor.markBold')}
              aria-pressed={editor.isActive('bold')}
              title={t('editor.markBold')}
              className={btnClass(editor.isActive('bold'))}
              onClick={() => editor.chain().focus().toggleBold().run()}
            >
              <strong aria-hidden="true">B</strong>
            </button>
            <button
              type="button"
              aria-label={t('editor.markItalic')}
              aria-pressed={editor.isActive('italic')}
              title={t('editor.markItalic')}
              className={btnClass(editor.isActive('italic'))}
              onClick={() => editor.chain().focus().toggleItalic().run()}
            >
              <em aria-hidden="true">I</em>
            </button>
            <button
              type="button"
              aria-label={t('editor.markUnderline')}
              aria-pressed={editor.isActive('underline')}
              title={t('editor.markUnderline')}
              className={btnClass(editor.isActive('underline'))}
              onClick={() => editor.chain().focus().toggleUnderline().run()}
            >
              <span className="underline" aria-hidden="true">
                U
              </span>
            </button>
            <button
              type="button"
              aria-label={t('editor.markStrike')}
              aria-pressed={editor.isActive('strike')}
              title={t('editor.markStrike')}
              className={btnClass(editor.isActive('strike'))}
              onClick={() => editor.chain().focus().toggleStrike().run()}
            >
              <span className="line-through" aria-hidden="true">
                S
              </span>
            </button>
            <button
              type="button"
              aria-label={t('editor.markCode')}
              aria-pressed={editor.isActive('code')}
              title={t('editor.markCode')}
              className={btnClass(editor.isActive('code'))}
              onClick={() => editor.chain().focus().toggleCode().run()}
            >
              <code aria-hidden="true">&lt;/&gt;</code>
            </button>
            <button
              type="button"
              aria-label={t('editor.markKbd')}
              aria-pressed={editor.isActive('kbd')}
              title={t('editor.markKbd')}
              className={btnClass(editor.isActive('kbd'))}
              onClick={() => editor.chain().focus().toggleMark('kbd').run()}
            >
              <span aria-hidden="true">Kbd</span>
            </button>
            <button
              type="button"
              aria-label={t('editor.markSup')}
              aria-pressed={editor.isActive('superscript')}
              title={t('editor.markSup')}
              className={btnClass(editor.isActive('superscript'))}
              onClick={() => editor.chain().focus().toggleSuperscript().run()}
            >
              <span aria-hidden="true">
                x<sup>2</sup>
              </span>
            </button>
            <button
              type="button"
              aria-label={t('editor.markSub')}
              aria-pressed={editor.isActive('subscript')}
              title={t('editor.markSub')}
              className={btnClass(editor.isActive('subscript'))}
              onClick={() => editor.chain().focus().toggleSubscript().run()}
            >
              <span aria-hidden="true">
                x<sub>2</sub>
              </span>
            </button>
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
                setAudioUploadError(null);
                setSubPanel((p) => (p === 'audio' ? 'none' : 'audio'));
              }}
            >
              <span aria-hidden="true">♪</span>
            </button>
            </div>
          </div>

          {subPanel === 'link' && (
            <div className="flex items-center gap-1.5 border-t border-ink/8 pt-1.5">
              <input
                ref={subPanelInputRef}
                type="url"
                value={inputDraft}
                onChange={(e) => setInputDraft(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
                    e.preventDefault();
                    applyLink();
                  }
                }}
                placeholder={t('editor.linkPrompt')}
                aria-label={t('editor.linkPrompt')}
                className="h-7 flex-1 rounded-lg border border-ink/14 bg-surface-soft px-2 text-xs text-ink focus:border-primary focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary"
              />
              <button type="button" className="btn btn--filled h-7 px-2 text-xs" onClick={applyLink}>
                {t('notebooks.confirm')}
              </button>
            </div>
          )}

          {subPanel === 'fn' && (
            <div className="flex items-center gap-1.5 border-t border-ink/8 pt-1.5">
              <input
                ref={subPanelInputRef}
                type="text"
                value={inputDraft}
                onChange={(e) => setInputDraft(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
                    e.preventDefault();
                    applyFootnoteRef();
                  }
                }}
                placeholder={t('editor.footnoteRefPrompt')}
                aria-label={t('editor.footnoteRefPrompt')}
                className="h-7 flex-1 rounded-lg border border-ink/14 bg-surface-soft px-2 text-xs text-ink focus:border-primary focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary"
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

          {subPanel === 'audio' && (
            <div className="flex flex-col gap-1.5 border-t border-ink/8 pt-1.5">
              <div className="flex items-center gap-1.5">
                <input
                  ref={audioFileInputRef}
                  type="file"
                  accept="audio/*"
                  className="hidden"
                  onChange={(e) => void handleAudioFileUpload(e.target.files?.[0])}
                />
                <button
                  type="button"
                  disabled={audioUploading}
                  className="btn btn--tonal h-7 px-2 text-xs"
                  onClick={() => audioFileInputRef.current?.click()}
                >
                  {audioUploading ? t('editor.audioUploading') : t('editor.audioUpload')}
                </button>
                <input
                  ref={subPanelInputRef}
                  type="url"
                  value={inputDraft}
                  onChange={(e) => setInputDraft(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
                      e.preventDefault();
                      applyAudioMark();
                    }
                  }}
                  placeholder={t('editor.audioMarkPrompt')}
                  aria-label={t('editor.audioMarkPrompt')}
                  className="h-7 flex-1 rounded-lg border border-ink/14 bg-surface-soft px-2 text-xs text-ink focus:border-primary focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary"
                />
                <button
                  type="button"
                  className="btn btn--filled h-7 px-2 text-xs"
                  onClick={() => applyAudioMark()}
                >
                  {t('notebooks.confirm')}
                </button>
              </div>
              {audioUploadError && <p className="text-xs text-danger">{audioUploadError}</p>}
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
                  aria-label={`${subPanel === 'color' ? t('editor.markColor') : t('editor.markHighlight')}: ${name}`}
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
