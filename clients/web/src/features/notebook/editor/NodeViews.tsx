import {
  NodeViewContent,
  NodeViewWrapper,
  useEditorState,
  type NodeViewProps,
} from '@tiptap/react';
import katex from 'katex';
import { useEffect, useRef, useState } from 'react';
import type { CalloutVariant } from '@core/blocks/block-api';
import { useTranslator } from '@core/i18n/translator';

const CALLOUT_VARIANTS: readonly CalloutVariant[] = [
  'note',
  'tip',
  'important',
  'warning',
  'caution',
];

const CODE_LANGUAGES: readonly string[] = [
  'text',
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

function renderKatexSafe(expression: string, displayMode: boolean): string | null {
  try {
    return katex.renderToString(expression, {
      displayMode,
      throwOnError: false,
      strict: false,
    });
  } catch {
    return null;
  }
}

export function InlineMathView({ node, editor, updateAttributes }: NodeViewProps) {
  const rawExpression: unknown = node.attrs['expression'];
  const expression = typeof rawExpression === 'string' ? rawExpression : '';
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });
  const [editing, setEditing] = useState(editable && expression.length === 0);
  const [draft, setDraft] = useState(expression);
  const inputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    if (editing && inputRef.current) {
      inputRef.current.focus();
      inputRef.current.select();
    }
  }, [editing]);

  function commit(): void {
    const trimmed = draft.trim();
    if (trimmed) {
      updateAttributes({ expression: trimmed });
    }
    setEditing(false);
  }

  if (editable && editing) {
    return (
      <NodeViewWrapper as="span" className="inline-flex items-center align-baseline">
        <input
          ref={inputRef}
          type="text"
          value={draft}
          onChange={(e) => setDraft(e.target.value)}
          onBlur={commit}
          onKeyDown={(e) => {
            if (e.key === 'Enter') {
              e.preventDefault();
              commit();
            } else if (e.key === 'Escape') {
              e.preventDefault();
              setDraft(expression);
              setEditing(false);
            }
          }}
          placeholder="x^2"
          className="h-6 min-w-16 rounded-md border border-primary/50 bg-card px-1.5 font-mono text-xs text-ink outline-none"
        />
      </NodeViewWrapper>
    );
  }

  const html = expression ? renderKatexSafe(expression, false) : null;

  return (
    <NodeViewWrapper
      as="span"
      className={`sn-inline-math ${editable ? 'cursor-pointer rounded px-1 hover:bg-primary/10' : ''}`}
      onClick={() => {
        if (editable) {
          setDraft(expression);
          setEditing(true);
        }
      }}
    >
      {html ? (
        <span dangerouslySetInnerHTML={{ __html: html }} />
      ) : expression ? (
        <span className="font-mono text-xs text-error">{expression}</span>
      ) : (
        <span className="font-mono text-xs text-muted">$...$</span>
      )}
    </NodeViewWrapper>
  );
}

export function CalloutNodeView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const variant = (node.attrs['variant'] as CalloutVariant | undefined) ?? 'note';
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });

  const labelMap: Record<CalloutVariant, string> = {
    note: t('editor.calloutNote'),
    tip: t('editor.calloutTip'),
    important: t('editor.calloutImportant'),
    warning: t('editor.calloutWarning'),
    caution: t('editor.calloutCaution'),
  };

  return (
    <NodeViewWrapper
      className={`sn-callout sn-callout--${variant}`}
      data-callout-variant={variant}
    >
      <div className="mb-1.5 flex items-center justify-between gap-2 select-none" contentEditable={false}>
        <span className="sn-callout__label text-xs font-semibold tracking-wide uppercase">
          {labelMap[variant]}
        </span>
        {editable && (
          <select
            aria-label={t('editor.blockCallout')}
            value={variant}
            onChange={(e) => updateAttributes({ variant: e.target.value as CalloutVariant })}
            className="cursor-pointer rounded-lg border border-ink/12 bg-surface-soft px-2 py-0.5 text-xs text-ink outline-none focus:border-primary"
          >
            {CALLOUT_VARIANTS.map((v) => (
              <option key={v} value={v}>
                {labelMap[v]}
              </option>
            ))}
          </select>
        )}
      </div>
      <NodeViewContent className="sn-callout__body" />
    </NodeViewWrapper>
  );
}

export function ToggleBlockView() {
  const t = useTranslator();
  const [open, setOpen] = useState(true);

  return (
    <NodeViewWrapper
      className={`sn-toggle ${open ? 'sn-toggle--open' : 'sn-toggle--closed'}`}
      data-toggle-open={open ? 'true' : 'false'}
    >
      <button
        type="button"
        contentEditable={false}
        onClick={() => setOpen((v) => !v)}
        aria-expanded={open}
        aria-label={t('editor.toggleSection')}
        className="sn-toggle__btn cursor-pointer"
      >
        <svg
          className={`h-3.5 w-3.5 transition-transform duration-150 ${open ? 'rotate-90' : ''}`}
          viewBox="0 0 24 24"
          fill="currentColor"
          aria-hidden="true"
        >
          <path d="M8 5v14l11-7z" />
        </svg>
      </button>
      <NodeViewContent className="sn-toggle__content min-w-0 flex-1" />
    </NodeViewWrapper>
  );
}

export function FootnoteBlockView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const rawIdentifier: unknown = node.attrs['identifier'];
  const identifier = typeof rawIdentifier === 'string' ? rawIdentifier : '1';
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });

  return (
    <NodeViewWrapper
      className="sn-footnote"
      data-footnote-id={identifier}
      id={`fn-${identifier}`}
    >
      <div className="flex shrink-0 items-start pt-0.5 select-none" contentEditable={false}>
        {editable ? (
          <label className="inline-flex items-center gap-0.5 rounded-md border border-ink/12 bg-surface-soft px-1.5 py-0.5 font-mono text-xs text-primary">
            <span>[^</span>
            <input
              type="text"
              aria-label={t('editor.footnoteIdLabel')}
              value={identifier}
              onChange={(e) => {
                const cleaned = e.target.value.replace(/[^a-zA-Z0-9_-]/g, '').slice(0, 64);
                updateAttributes({ identifier: cleaned || '1' });
              }}
              className="w-10 bg-transparent text-ink outline-none"
            />
            <span>]</span>
          </label>
        ) : (
          <span className="rounded-md bg-primary/12 px-1.5 py-0.5 font-mono text-xs font-medium text-primary">
            [^{identifier}]
          </span>
        )}
      </div>
      <NodeViewContent className="sn-footnote__body min-w-0 flex-1" />
    </NodeViewWrapper>
  );
}

export function CodeBlockNodeView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const rawLanguage: unknown = node.attrs['language'];
  const rawCaption: unknown = node.attrs['caption'];
  const language = typeof rawLanguage === 'string' ? rawLanguage : 'text';
  const caption = typeof rawCaption === 'string' ? rawCaption : '';
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });
  const [copied, setCopied] = useState(false);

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
          <span className="font-mono text-[0.7rem] uppercase tracking-wider text-muted">
            {language || 'text'}
          </span>
        )}

        <button
          type="button"
          onClick={() => void handleCopy()}
          className="cursor-pointer rounded-md px-2 py-0.5 text-xs text-muted transition-colors hover:bg-ink/6 hover:text-ink"
        >
          {copied ? t('notebooks.copied') : t('editor.codeCopy')}
        </button>
      </div>

      <pre className="sn-code-block__pre">
        <NodeViewContent as="div" className="sn-code-block__code" />
      </pre>

      {(editable || caption) && (
        <div
          className="border-t border-ink/8 px-3 py-1.5 text-xs text-muted"
          contentEditable={false}
        >
          {editable ? (
            <input
              type="text"
              value={caption}
              onChange={(e) => updateAttributes({ caption: e.target.value || null })}
              placeholder={t('editor.codeCaptionPlaceholder')}
              className="w-full bg-transparent text-xs text-muted outline-none placeholder:text-muted/60 focus:text-ink"
            />
          ) : (
            <span>{caption}</span>
          )}
        </div>
      )}
    </NodeViewWrapper>
  );
}

export function ImageBlockView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const rawUrl: unknown = node.attrs['url'];
  const rawAlt: unknown = node.attrs['alt'];
  const rawCaption: unknown = node.attrs['caption'];
  const url = typeof rawUrl === 'string' ? rawUrl : '';
  const alt = typeof rawAlt === 'string' ? rawAlt : '';
  const caption = typeof rawCaption === 'string' ? rawCaption : '';
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });
  const [editing, setEditing] = useState(editable && url.length === 0);
  const [urlDraft, setUrlDraft] = useState(url);
  const [altDraft, setAltDraft] = useState(alt);
  const [captionDraft, setCaptionDraft] = useState(caption);

  function save(): void {
    updateAttributes({
      url: urlDraft.trim(),
      alt: altDraft.trim() || null,
      caption: captionDraft.trim() || null,
    });
    setEditing(false);
  }

  return (
    <NodeViewWrapper className="sn-image-block my-4" contentEditable={false}>
      {editable && editing ? (
        <div className="flex flex-col gap-2.5 rounded-2xl border border-line-strong/40 bg-card/85 p-4">
          <div className="flex flex-col gap-1">
            <label className="text-xs font-medium text-muted">{t('editor.imageUrlLabel')}</label>
            <input
              type="url"
              value={urlDraft}
              onChange={(e) => setUrlDraft(e.target.value)}
              placeholder="https://..."
              className="text-input h-9 text-xs"
            />
          </div>
          <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
            <div className="flex flex-col gap-1">
              <label className="text-xs font-medium text-muted">{t('editor.imageAltLabel')}</label>
              <input
                type="text"
                value={altDraft}
                onChange={(e) => setAltDraft(e.target.value)}
                className="text-input h-9 text-xs"
              />
            </div>
            <div className="flex flex-col gap-1">
              <label className="text-xs font-medium text-muted">
                {t('editor.imageCaptionLabel')}
              </label>
              <input
                type="text"
                value={captionDraft}
                onChange={(e) => setCaptionDraft(e.target.value)}
                className="text-input h-9 text-xs"
              />
            </div>
          </div>
          <div className="flex justify-end gap-2">
            <button
              type="button"
              className="btn btn--text h-8 text-xs"
              onClick={() => {
                setUrlDraft(url);
                setAltDraft(alt);
                setCaptionDraft(caption);
                setEditing(false);
              }}
            >
              {t('editor.cancel')}
            </button>
            <button type="button" className="btn btn--filled h-8 text-xs" onClick={save}>
              {t('notebooks.confirm')}
            </button>
          </div>
        </div>
      ) : url ? (
        <figure className="group relative flex flex-col items-center gap-2">
          <img
            src={url}
            alt={alt}
            className="max-h-[32rem] max-w-full rounded-xl border border-ink/10 object-contain"
          />
          {caption && <figcaption className="text-center text-xs text-muted">{caption}</figcaption>}
          {editable && (
            <button
              type="button"
              onClick={() => {
                setUrlDraft(url);
                setAltDraft(alt);
                setCaptionDraft(caption);
                setEditing(true);
              }}
              className="btn btn--tonal absolute top-2 right-2 h-7 px-2.5 text-xs opacity-0 transition-opacity group-hover:opacity-100 focus:opacity-100"
            >
              {t('editor.imageEdit')}
            </button>
          )}
        </figure>
      ) : (
        <button
          type="button"
          disabled={!editable}
          onClick={() => setEditing(true)}
          className="flex w-full cursor-pointer items-center justify-center rounded-2xl border border-dashed border-line-strong/50 bg-card/50 py-8 text-sm text-muted transition-colors hover:border-primary/50 hover:text-ink"
        >
          {t('editor.imagePlaceholder')}
        </button>
      )}
    </NodeViewWrapper>
  );
}

export function MathBlockView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const rawExpression: unknown = node.attrs['expression'];
  const expression = typeof rawExpression === 'string' ? rawExpression : '';
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });
  const [editing, setEditing] = useState(editable && expression.length === 0);
  const [draft, setDraft] = useState(expression);
  const textareaRef = useRef<HTMLTextAreaElement | null>(null);

  useEffect(() => {
    if (editing && textareaRef.current) {
      textareaRef.current.focus();
    }
  }, [editing]);

  function commit(): void {
    updateAttributes({ expression: draft });
    setEditing(false);
  }

  const activeSource = editing ? draft : expression;
  const previewHtml = activeSource.trim() ? renderKatexSafe(activeSource, true) : null;

  return (
    <NodeViewWrapper className="sn-math-block my-4" contentEditable={false}>
      {editable && editing ? (
        <div className="flex flex-col gap-2 rounded-2xl border border-primary/40 bg-card/85 p-3">
          <textarea
            ref={textareaRef}
            rows={3}
            value={draft}
            onChange={(e) => setDraft(e.target.value)}
            onBlur={commit}
            onKeyDown={(e) => {
              if ((e.metaKey || e.ctrlKey) && e.key === 'Enter') {
                e.preventDefault();
                e.stopPropagation();
                commit();
              } else if (e.key === 'Escape') {
                e.preventDefault();
                e.stopPropagation();
                setDraft(expression);
                setEditing(false);
              }
            }}
            placeholder={t('editor.mathPlaceholder')}
            className="w-full resize-y rounded-xl border border-ink/12 bg-surface-soft p-2.5 font-mono text-xs text-ink outline-none focus:border-primary"
          />
          {previewHtml ? (
            <div
              className="overflow-x-auto rounded-xl bg-surface-soft/60 px-3 py-2 text-center"
              dangerouslySetInnerHTML={{ __html: previewHtml }}
            />
          ) : activeSource.trim() ? (
            <div className="overflow-x-auto rounded-xl bg-surface-soft/60 px-3 py-2 text-center font-mono text-xs text-error">
              {activeSource}
            </div>
          ) : null}
        </div>
      ) : (
        <div
          onClick={() => {
            if (editable) {
              setDraft(expression);
              setEditing(true);
            }
          }}
          className={`overflow-x-auto rounded-2xl border border-ink/8 bg-card/55 px-4 py-3 text-center ${
            editable ? 'cursor-pointer transition-colors hover:border-primary/40' : ''
          }`}
        >
          {previewHtml ? (
            <div dangerouslySetInnerHTML={{ __html: previewHtml }} />
          ) : activeSource.trim() ? (
            <span className="font-mono text-xs text-error">{activeSource}</span>
          ) : (
            <span className="text-xs text-muted">
              {editable ? t('editor.mathClickToEdit') : t('editor.mathEmpty')}
            </span>
          )}
        </div>
      )}
    </NodeViewWrapper>
  );
}
