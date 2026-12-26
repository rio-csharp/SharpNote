import { NodeViewContent, NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { isMermaidLanguage } from '../mermaid-language';
import { MermaidDiagram } from '../MermaidDiagram';
import { MermaidLightbox } from '../MermaidLightbox';

const CODE_LANGUAGES: readonly string[] = [
  'text',
  'mermaid',
  'typescript',
  'javascript',
  'csharp',
  'python',
  'go',
  'rust',
  'java',
  'cpp',
  'c',
  'html',
  'css',
  'json',
  'yaml',
  'xml',
  'sql',
  'bash',
  'powershell',
  'markdown',
  'diff',
];

export function CodeBlockNodeView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const rawLanguage: unknown = node.attrs['language'];
  const rawCaption: unknown = node.attrs['caption'];
  const language = typeof rawLanguage === 'string' ? rawLanguage : 'text';
  const caption = typeof rawCaption === 'string' ? rawCaption : '';
  const isMermaid = isMermaidLanguage(language);
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });
  const [copied, setCopied] = useState(false);
  const [showSource, setShowSource] = useState(false);
  const [lightboxOpen, setLightboxOpen] = useState(false);
  const hasMermaidCode = isMermaid && node.textContent.trim().length > 0;

  async function handleCopy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(node.textContent);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      // Ignore clipboard permission errors in restricted contexts.
    }
  }

  return (
    <NodeViewWrapper className="sn-code-block">
      <div
        className="flex items-center justify-between gap-2 border-b border-ink/8 px-3 py-1.5 text-xs text-muted select-none"
        contentEditable={false}
      >
        {editable ? (
          <select
            aria-label={t('editor.codeLanguage')}
            value={language || 'text'}
            onChange={(e) => updateAttributes({ language: e.target.value })}
            className="cursor-pointer rounded-md border border-ink/12 bg-surface-soft px-2 py-0.5 font-mono text-xs text-ink outline-none focus:border-primary"
          >
            {!CODE_LANGUAGES.includes(language) && language && (
              <option value={language}>{language}</option>
            )}
            {CODE_LANGUAGES.map((lang) => (
              <option key={lang} value={lang}>
                {lang}
              </option>
            ))}
          </select>
        ) : (
          <span className="font-mono text-[0.7rem] tracking-wider text-muted uppercase">
            {language || 'text'}
          </span>
        )}

        <div className="flex items-center gap-1">
          {hasMermaidCode && (
            <button
              type="button"
              onClick={() => setLightboxOpen(true)}
              className="cursor-pointer rounded-md px-2 py-0.5 text-xs text-muted transition-colors hover:bg-ink/6 hover:text-ink"
            >
              {t('editor.mermaidExpand')}
            </button>
          )}
          {isMermaid && !editable && (
            <button
              type="button"
              onClick={() => setShowSource((prev) => !prev)}
              className="cursor-pointer rounded-md px-2 py-0.5 text-xs text-muted transition-colors hover:bg-ink/6 hover:text-ink"
            >
              {showSource ? t('editor.mermaidViewDiagram') : t('editor.mermaidViewCode')}
            </button>
          )}
          <button
            type="button"
            onClick={() => void handleCopy()}
            className="cursor-pointer rounded-md px-2 py-0.5 text-xs text-muted transition-colors hover:bg-ink/6 hover:text-ink"
          >
            {copied ? t('notebooks.copied') : t('editor.codeCopy')}
          </button>
        </div>
      </div>

      <pre
        className={`sn-code-block__pre ${isMermaid && !editable && !showSource ? 'hidden' : ''}`}
      >
        <NodeViewContent as="div" className="sn-code-block__code" />
      </pre>

      {isMermaid && (
        <div
          className={`${editable ? 'border-t border-ink/8 bg-surface-soft/35' : ''} ${!editable && showSource ? 'hidden' : ''}`}
          contentEditable={false}
        >
          <MermaidDiagram code={node.textContent} debounceMs={editable ? 450 : 0} />
        </div>
      )}

      {(editable || caption) && (
        <div
          className={`border-t border-ink/8 px-3 py-1.5 text-xs text-muted ${isMermaid ? 'text-center' : ''}`}
          contentEditable={false}
        >
          {editable ? (
            <input
              type="text"
              value={caption}
              onChange={(e) => updateAttributes({ caption: e.target.value || null })}
              placeholder={t('editor.codeCaptionPlaceholder')}
              aria-label={t('editor.codeCaptionPlaceholder')}
              className={`w-full bg-transparent text-xs text-muted placeholder:text-muted/60 focus:text-ink focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary ${isMermaid ? 'text-center' : ''}`}
            />
          ) : (
            <span>{caption}</span>
          )}
        </div>
      )}
      {lightboxOpen && hasMermaidCode && (
        <MermaidLightbox
          code={node.textContent}
          title={caption || undefined}
          onClose={() => setLightboxOpen(false)}
        />
      )}
    </NodeViewWrapper>
  );
}
