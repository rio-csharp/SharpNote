import { NodeViewContent, NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { CopyCodeButton } from '../CopyCodeButton';
import { isDirectoryTreeLanguage } from '../directory-tree-language';
import {
  DirectoryTreeActionButtons,
  DirectoryTreeModeSwitch,
  DirectoryTreeView,
} from '../DirectoryTreeView';
import { SegmentedSwitch } from '../SegmentedSwitch';
import { useDirectoryTreeController } from '../use-directory-tree-controller';
import { isMermaidLanguage } from '../mermaid-language';
import { MermaidDiagram } from '../MermaidDiagram';
import { MermaidLightbox } from '../MermaidLightbox';

const CODE_LANGUAGES: readonly string[] = [
  'text',
  'mermaid',
  'tree',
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
  const isDirectoryTree = isDirectoryTreeLanguage(language);
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });
  const [showSource, setShowSource] = useState(false);
  const [lightboxOpen, setLightboxOpen] = useState(false);
  const hasMermaidCode = isMermaid && node.textContent.trim().length > 0;
  const treeController = useDirectoryTreeController(node.textContent, isDirectoryTree && !editable);
  const hasRenderedTree = isDirectoryTree && !editable && treeController.parsed !== null;
  const hidePre =
    (isMermaid && !editable && !showSource) || (hasRenderedTree && !treeController.showSource);

  const isMermaidCanvasMode = isMermaid && !editable && !showSource;

  const mermaidExpandButton = hasMermaidCode ? (
    <button
      type="button"
      onClick={() => setLightboxOpen(true)}
      className="cursor-pointer rounded-md px-2 py-0.5 text-xs text-muted transition-colors hover:bg-ink/6 hover:text-ink"
    >
      {t('editor.mermaidExpand')}
    </button>
  ) : null;

  const mermaidModeSwitch =
    isMermaid && !editable ? (
      <SegmentedSwitch
        label="Mermaid"
        leftLabel={t('editor.mermaidViewDiagram')}
        rightLabel={t('editor.mermaidViewCode')}
        isRightActive={showSource}
        onSelectLeft={() => setShowSource(false)}
        onSelectRight={() => setShowSource(true)}
      />
    ) : null;

  return (
    <NodeViewWrapper className={`sn-code-block ${isMermaid ? 'sn-code-block--mermaid' : ''}`}>
      <div className="sn-code-block__card group/code">
        {isMermaidCanvasMode ? (
          <div
            className="absolute top-2 right-2.5 z-10 flex items-center gap-1.5 text-xs whitespace-nowrap text-muted opacity-80 transition-opacity select-none group-hover/code:opacity-100 focus-within:opacity-100 [@media(hover:none)]:opacity-100"
            contentEditable={false}
          >
            {mermaidExpandButton}
            <CopyCodeButton code={node.textContent} />
            {mermaidModeSwitch}
          </div>
        ) : (
          <div
            className="sn-code-block__header flex items-center justify-between gap-2 border-b border-ink/6 px-3 py-1 text-xs text-muted select-none"
            contentEditable={false}
          >
            <div className={`min-w-0 ${!editable && caption && !isMermaid ? 'flex-1' : ''}`}>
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
                <span className="block truncate font-mono text-[0.7rem] tracking-wider text-muted uppercase">
                  {hasRenderedTree ? t('editor.treeTitle') : language || 'text'}
                </span>
              )}
            </div>

            {!editable && caption && !isMermaid && (
              <span
                className="min-w-0 truncate text-center text-[11px] text-muted/85"
                title={caption}
              >
                {caption}
              </span>
            )}

            <div
              className={`flex shrink-0 items-center justify-end gap-1.5 ${!editable && caption && !isMermaid ? 'flex-1' : ''}`}
            >
              {hasRenderedTree && <DirectoryTreeActionButtons controller={treeController} />}
              {mermaidExpandButton}
              <CopyCodeButton code={node.textContent} />
              {hasRenderedTree && <DirectoryTreeModeSwitch controller={treeController} />}
              {mermaidModeSwitch}
            </div>
          </div>
        )}

        <pre className={`sn-code-block__pre ${hidePre ? 'hidden' : ''}`}>
          <NodeViewContent as="div" className="sn-code-block__code" />
        </pre>

        {hasRenderedTree && !treeController.showSource && (
          <div contentEditable={false}>
            <DirectoryTreeView controller={treeController} />
          </div>
        )}

        {isMermaid && (
          <div
            className={`sn-mermaid-canvas ${editable ? 'border-t border-ink/8' : 'pt-9 pb-3'} ${!editable && showSource ? 'hidden' : ''}`}
            contentEditable={false}
          >
            <MermaidDiagram code={node.textContent} debounceMs={editable ? 450 : 0} />
          </div>
        )}

        {editable && (
          <div
            className={`sn-code-block__caption border-t border-ink/6 px-3.5 py-1.5 text-[11px] text-muted/85 ${isMermaid ? 'text-center' : ''}`}
            contentEditable={false}
          >
            <input
              type="text"
              value={caption}
              onChange={(e) => updateAttributes({ caption: e.target.value || null })}
              placeholder={t('editor.codeCaptionPlaceholder')}
              aria-label={t('editor.codeCaptionPlaceholder')}
              className={`w-full bg-transparent text-xs text-muted placeholder:text-muted/60 focus:text-ink focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary ${isMermaid ? 'text-center' : ''}`}
            />
          </div>
        )}
      </div>

      {!editable && isMermaid && caption && (
        <div className="mt-1.5 text-center text-xs text-muted/85" contentEditable={false}>
          <span>{caption}</span>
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
