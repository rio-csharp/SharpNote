import { NodeViewContent, NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useState } from 'react';
import type { CalloutVariant } from '@core/blocks/block-api';
import { useTranslator } from '@core/i18n/translator';

const CALLOUT_VARIANTS: readonly CalloutVariant[] = [
  'note',
  'tip',
  'important',
  'warning',
  'caution',
];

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
      <div
        className="mb-1.5 flex items-center justify-between gap-2 select-none"
        contentEditable={false}
      >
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
