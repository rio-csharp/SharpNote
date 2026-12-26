import { NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useEffect, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';

const loadRenderer = () => import('./render-katex');
type MathRenderer = Awaited<ReturnType<typeof loadRenderer>>;

let rendererPromise: Promise<MathRenderer> | undefined;

function useMathRenderer() {
  const [renderer, setRenderer] = useState<MathRenderer | null>(null);

  useEffect(() => {
    rendererPromise ??= loadRenderer();
    void rendererPromise.then(setRenderer, () => {
      rendererPromise = undefined;
    });
  }, []);

  return renderer;
}

export function InlineMathView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const rawExpression: unknown = node.attrs['expression'];
  const expression = typeof rawExpression === 'string' ? rawExpression : '';
  const editable = useEditorState({
    editor,
    selector: (ctx) => Boolean(ctx.editor.options.editable),
  });
  const [editing, setEditing] = useState(editable && expression.length === 0);
  const [draft, setDraft] = useState(expression);
  const renderer = useMathRenderer();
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
            if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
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

  const html = expression ? renderer?.renderKatexSafe(expression, false) : null;

  return (
    <NodeViewWrapper
      as="span"
      role={editable ? 'button' : undefined}
      tabIndex={editable ? 0 : undefined}
      aria-label={editable ? t('editor.mathClickToEdit') : undefined}
      className={`sn-inline-math ${editable ? 'cursor-pointer rounded px-1 hover:bg-primary/10 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary' : ''}`}
      onClick={() => {
        if (editable) {
          setDraft(expression);
          setEditing(true);
        }
      }}
      onKeyDown={(e: React.KeyboardEvent<HTMLSpanElement>) => {
        if (editable && (e.key === 'Enter' || e.key === ' ')) {
          e.preventDefault();
          setDraft(expression);
          setEditing(true);
        }
      }}
    >
      {html ? (
        <span dangerouslySetInnerHTML={{ __html: html }} />
      ) : expression ? (
        <span className={`font-mono text-xs ${renderer ? 'text-error' : ''}`}>{expression}</span>
      ) : (
        <span className="font-mono text-xs text-muted">$...$</span>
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

  const renderer = useMathRenderer();
  const activeSource = editing ? draft : expression;
  const previewHtml = activeSource.trim() ? renderer?.renderKatexSafe(activeSource, true) : null;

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
            <div
              className={`overflow-x-auto rounded-xl bg-surface-soft/60 px-3 py-2 text-center font-mono text-xs ${renderer ? 'text-error' : ''}`}
            >
              {activeSource}
            </div>
          ) : null}
        </div>
      ) : (
        <div
          role={editable ? 'button' : undefined}
          tabIndex={editable ? 0 : undefined}
          aria-label={editable ? t('editor.mathClickToEdit') : undefined}
          onClick={() => {
            if (editable) {
              setDraft(expression);
              setEditing(true);
            }
          }}
          onKeyDown={(e) => {
            if (editable && (e.key === 'Enter' || e.key === ' ')) {
              e.preventDefault();
              setDraft(expression);
              setEditing(true);
            }
          }}
          className={`overflow-x-auto rounded-2xl border border-ink/8 bg-card/55 px-4 py-3 text-center ${
            editable
              ? 'cursor-pointer transition-colors hover:border-primary/40 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary'
              : ''
          }`}
        >
          {previewHtml ? (
            <div dangerouslySetInnerHTML={{ __html: previewHtml }} />
          ) : activeSource.trim() ? (
            <span className={`font-mono text-xs ${renderer ? 'text-error' : ''}`}>
              {activeSource}
            </span>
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
