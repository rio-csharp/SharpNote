import { NodeViewWrapper, useEditorState, type NodeViewProps } from '@tiptap/react';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import {
  useEditorLocalDirty,
  useEditorSaveFlush,
  useMediaAccess,
} from '@core/media/use-media-url';
import { useEditorMediaUpload } from './use-editor-media-upload';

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
  const urlDraftRef = useRef(urlDraft);
  const altDraftRef = useRef(altDraft);
  const captionDraftRef = useRef(captionDraft);
  useEffect(() => {
    urlDraftRef.current = urlDraft;
    altDraftRef.current = altDraft;
    captionDraftRef.current = captionDraft;
  }, [urlDraft, altDraft, captionDraft]);

  const {
    inputRef: imageInputRef,
    uploading,
    error: uploadError,
    clearError: clearUploadError,
    upload: uploadImage,
  } = useEditorMediaUpload({ editor, kind: 'image' });
  const hasLocalDraftChanges =
    editable && editing && (urlDraft !== url || altDraft !== alt || captionDraft !== caption);
  useEditorLocalDirty(hasLocalDraftChanges);
  const { url: displayUrl, restricted: mediaRestricted } = useMediaAccess(url);

  function save(): void {
    updateAttributes({
      url: urlDraftRef.current.trim(),
      alt: altDraftRef.current.trim() || null,
      caption: captionDraftRef.current.trim() || null,
    });
    setEditing(false);
  }

  useEditorSaveFlush(editable && editing, save);

  function openEditForm(): void {
    setUrlDraft(url);
    setAltDraft(alt);
    setCaptionDraft(caption);
    clearUploadError();
    setEditing(true);
  }

  return (
    <NodeViewWrapper className="sn-image-block my-4" contentEditable={false}>
      {editable && editing ? (
        <div className="flex flex-col gap-2.5 rounded-2xl border border-line-strong/40 bg-card/85 p-4">
          <div className="flex flex-wrap items-center gap-2">
            <input
              ref={imageInputRef}
              type="file"
              accept="image/jpeg,image/png,image/gif,image/webp,image/avif"
              className="hidden"
              onChange={(e) =>
                void uploadImage(e.target.files?.[0], (uploaded) => {
                  const latestAlt = altDraftRef.current.trim();
                  const latestCaption = captionDraftRef.current.trim();
                  setUrlDraft(uploaded.url);
                  if (!latestAlt) {
                    setAltDraft(uploaded.fileName);
                  }
                  updateAttributes({
                    url: uploaded.url,
                    alt: latestAlt || uploaded.fileName,
                    caption: latestCaption || null,
                  });
                  setEditing(false);
                })
              }
            />
            <button
              type="button"
              disabled={uploading}
              onClick={() => imageInputRef.current?.click()}
              className="btn btn--tonal h-8 text-xs"
            >
              {uploading ? t('editor.imageUploading') : t('editor.imageUpload')}
            </button>
            {uploadError && <span className="text-xs text-danger">{uploadError}</span>}
          </div>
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
      ) : url && mediaRestricted ? (
        <div className="group relative flex flex-col items-center gap-1.5 rounded-2xl border border-dashed border-line-strong/45 bg-card/60 px-4 py-6 text-center">
          <span className="text-lg" aria-hidden="true">
            🔒
          </span>
          <p className="text-xs font-medium text-muted">{t('editor.mediaRestricted')}</p>
          {caption && <p className="text-xs text-muted/80">{caption}</p>}
          {editable && (
            <button
              type="button"
              onClick={openEditForm}
              className="btn btn--tonal mt-1 h-7 px-2.5 text-xs"
            >
              {t('editor.imageEdit')}
            </button>
          )}
        </div>
      ) : url ? (
        <figure className="group relative flex flex-col items-center gap-2">
          <img
            src={displayUrl || undefined}
            alt={alt}
            className="max-h-[32rem] max-w-full rounded-xl border border-ink/10 object-contain"
          />
          {caption && <figcaption className="text-center text-xs text-muted">{caption}</figcaption>}
          {editable && (
            <button
              type="button"
              onClick={openEditForm}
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
