import { NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useId, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';

export function ImageBlockView({ node, editor, updateAttributes }: NodeViewProps) {
  const t = useTranslator();
  const idPrefix = useId();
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
            <label htmlFor={`${idPrefix}-url`} className="text-xs font-medium text-muted">
              {t('editor.imageUrlLabel')}
            </label>
            <input
              id={`${idPrefix}-url`}
              type="url"
              value={urlDraft}
              onChange={(e) => setUrlDraft(e.target.value)}
              placeholder="https://..."
              className="text-input h-9 text-xs"
            />
          </div>
          <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
            <div className="flex flex-col gap-1">
              <label htmlFor={`${idPrefix}-alt`} className="text-xs font-medium text-muted">
                {t('editor.imageAltLabel')}
              </label>
              <input
                id={`${idPrefix}-alt`}
                type="text"
                value={altDraft}
                onChange={(e) => setAltDraft(e.target.value)}
                className="text-input h-9 text-xs"
              />
            </div>
            <div className="flex flex-col gap-1">
              <label htmlFor={`${idPrefix}-caption`} className="text-xs font-medium text-muted">
                {t('editor.imageCaptionLabel')}
              </label>
              <input
                id={`${idPrefix}-caption`}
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
