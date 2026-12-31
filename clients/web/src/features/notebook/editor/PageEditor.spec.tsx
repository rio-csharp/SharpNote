import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import type { Editor } from '@tiptap/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { blockApi, type BlockResponse } from '@core/blocks/block-api';
import { resetEditorFontSizeStoreForTest } from '@core/editor/editor-font-size-store';
import { HttpError } from '@core/http/http-error';
import { resetI18nStoreForTest, useI18nStore } from '@core/i18n/translator';
import { mediaApi } from '@core/media/media-api';
import { resetRevokedAccessForTest } from '@core/query/notebook-cache';
import type { PageDetail } from '@core/pages/page-api';
import * as auth from '@core/auth/auth-store';
import * as storage from '@core/drafts/draft-storage';
import { PageEditor } from './PageEditor';

function makePage(overrides?: Partial<PageDetail>): PageDetail {
  return {
    id: 'page-1',
    notebookId: 'nb-1',
    parentId: null,
    title: 'Getting Started',
    icon: null,
    slug: 'getting-started',
    createdAtUtc: '2026-01-01T00:00:00Z',
    updatedAtUtc: '2026-01-01T00:00:00Z',
    ...overrides,
  };
}

function makeBlocks(): BlockResponse[] {
  return [
    {
      id: '00000000-0000-0000-0000-000000000001',
      parentBlockId: null,
      type: 'heading',
      content: { level: 2, spans: [{ text: 'Overview' }] },
      version: 1,
    },
    {
      id: '00000000-0000-0000-0000-000000000002',
      parentBlockId: null,
      type: 'paragraph',
      content: { spans: [{ text: 'Hello SharpNote' }] },
      version: 1,
    },
  ];
}

function renderEditor(props?: {
  page?: PageDetail;
  canWrite?: boolean;
  onPageUpdated?: () => void;
  onOutlineChange?: (items: { id: string; level: number; text: string }[]) => void;
  onDirtyChange?: (dirty: boolean) => void;
}) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <PageEditor
        page={props?.page ?? makePage()}
        accessCode={null}
        canWrite={props?.canWrite ?? true}
        onPageUpdated={props?.onPageUpdated ?? vi.fn()}
        onOutlineChange={props?.onOutlineChange ?? vi.fn()}
        onDirtyChange={props?.onDirtyChange}
      />
    </QueryClientProvider>,
  );
}

async function downloadDraft(
  user: ReturnType<typeof userEvent.setup>,
  expectedDownload = 'getting-started.draft.sharpnote',
): Promise<string> {
  const create = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:draft');
  const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
  const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);

  await user.click(screen.getByRole('button', { name: 'Download draft' }));
  expect(click).toHaveBeenCalledOnce();
  const link = click.mock.contexts[0];
  expect(link).toMatchObject({ download: expectedDownload, href: 'blob:draft' });
  expect(link).not.toBeInTheDocument();
  await waitFor(() => expect(revoke).toHaveBeenCalledWith('blob:draft'));
  const blob = create.mock.calls[0]?.[0];
  if (!(blob instanceof Blob)) throw new Error('Expected a draft Blob');
  return blob.text();
}

describe('PageEditor', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
    resetI18nStoreForTest();
    resetEditorFontSizeStoreForTest();
    resetRevokedAccessForTest();
  });

  it('imports a native file in append mode by default and displays the returned blocks', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue([]);
    const upload = vi.spyOn(blockApi, 'importNative').mockResolvedValue(makeBlocks());
    const updated = vi.fn();
    renderEditor({ onPageUpdated: updated });
    await user.click(await screen.findByRole('button', { name: 'Page actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Import SharpNote' }));
    const text = '{"schemaVersion":1,"blocks":[]}';
    const file = new File([text], 'backup.sharpnote');
    Object.defineProperty(file, 'text', { value: () => Promise.resolve(text) });
    await user.upload(screen.getByLabelText('Choose a .sharpnote file'), file);
    await user.click(screen.getByRole('button', { name: 'Import' }));
    expect(await screen.findByText('Hello SharpNote')).toBeInTheDocument();
    expect(upload).toHaveBeenCalledWith('page-1', { document: text, mode: 'append' });
    expect(updated).toHaveBeenCalledOnce();
  });

  it.each(['exact match', 'different ID', 'failed read', 'newer edit'])(
    'checks a lost insert response without repeating the write: %s',
    async (outcome) => {
      const user = userEvent.setup();
      const list = vi.spyOn(blockApi, 'list').mockResolvedValueOnce([]);
      const updated = vi.fn();
      const { container } = renderEditor({ onPageUpdated: updated });
      await user.click(await screen.findByRole('button', { name: 'Edit' }));
      const { editor } = container.querySelector<HTMLElement & { editor: Editor }>('.ProseMirror')!;
      act(() => {
        editor.commands.insertContent('New');
      });

      const save = vi.spyOn(blockApi, 'applyBatch').mockRejectedValue(
        new HttpError(0, 'Network error', '/api/pages/page-1/blocks/batch', null),
      );
      list.mockImplementationOnce(() => {
        if (outcome === 'failed read') return Promise.reject(new Error('offline'));
        if (outcome === 'newer edit') editor.commands.insertContent('er');
        const id = outcome === 'different ID' ? makeBlocks()[1]!.id : save.mock.calls[0]![1].ops[0]!.blockId!;
        return Promise.resolve<BlockResponse[]>([
          { id, parentBlockId: null, type: 'paragraph', content: { spans: [{ text: 'New' }] }, version: 1 },
        ]);
      });

      await user.click(screen.getByRole('button', { name: 'Save' }));
      const confirmed = outcome === 'exact match';
      await screen.findByRole('button', { name: confirmed ? 'Edit' : 'Save' });
      await waitFor(() => expect(list).toHaveBeenCalledTimes(2));
      await waitFor(() => expect(editor.isEditable).toBe(!confirmed));
      expect(updated).toHaveBeenCalledTimes(confirmed ? 1 : 0);
      expect(save).toHaveBeenCalledOnce();
      expect(editor.getText()).toBe(outcome === 'newer edit' ? 'Newer' : 'New');

      if (outcome === 'newer edit') {
        act(() => {
          editor.commands.clearContent();
        });
        save.mockResolvedValueOnce({ results: [], pageUpdatedAtUtc: '' });
        list.mockResolvedValueOnce([]);
        await user.click(screen.getByRole('button', { name: 'Save' }));
        await screen.findByRole('button', { name: 'Edit' });
        expect(save).toHaveBeenCalledTimes(2);
        expect(save.mock.calls[1]![1].ops).toMatchObject([
          { op: 'delete', blockId: save.mock.calls[0]![1].ops[0]!.blockId, baseVersion: 1 },
        ]);
      }

      if (outcome === 'failed read') {
        list.mockRejectedValueOnce(new Error('still offline')).mockResolvedValueOnce([]);
        await user.click(screen.getByRole('button', { name: 'Cancel' }));
        await user.click(await screen.findByRole('button', { name: 'Discard changes' }));
        await user.click(await screen.findByRole('button', { name: 'Reload latest' }));
        await waitFor(() => expect(list).toHaveBeenCalledTimes(3));
        expect(screen.queryByText(/Saved, but/)).not.toBeInTheDocument();
        await user.click(await screen.findByRole('button', { name: 'Reload latest' }));
        expect(await screen.findByRole('button', { name: 'Edit' })).toBeEnabled();
        expect(save).toHaveBeenCalledOnce();
      }
    },
  );

  it('retries only the read after a successful write and failed refresh', async () => {
    const user = userEvent.setup();
    const blocks = makeBlocks();
    blocks[1]!.type = 'code';
    blocks[1]!.content = { code: 'x', language: 'python', caption: null };
    vi.spyOn(blockApi, 'list')
      .mockResolvedValueOnce(blocks)
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValue(makeBlocks());
    const save = vi
      .spyOn(blockApi, 'applyBatch')
      .mockResolvedValue({ results: [], pageUpdatedAtUtc: '' });
    renderEditor();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    await user.selectOptions(screen.getByLabelText('Language'), 'typescript');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    const reload = await screen.findByRole('button', { name: 'Reload latest' });
    expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull();
    await user.click(reload);
    expect(await screen.findByText('Hello SharpNote')).toBeInTheDocument();
    expect(save).toHaveBeenCalledOnce();
  });

  it('renders inline and block formulas on demand and previews the latest edit', async () => {
    const user = userEvent.setup();
    const blocks = makeBlocks();
    blocks[0]!.type = 'paragraph';
    blocks[0]!.content = { spans: [{ text: 'x^2', marks: [{ kind: 'math' }] }] };
    blocks[1]!.type = 'math';
    blocks[1]!.content = { expression: 'a+b' };
    vi.spyOn(blockApi, 'list').mockResolvedValue(blocks);

    const { container } = renderEditor();
    const source = (selector: string) =>
      container.querySelector(`${selector} .katex annotation`)?.textContent;
    await waitFor(() => expect(source('.sn-inline-math')).toBe('x^2'));
    expect(source('.sn-math-block .katex-display')).toBe('a+b');

    await user.click(screen.getByRole('button', { name: 'Edit' }));
    const formulas = screen.getAllByRole('button', { name: 'Click to edit formula' });
    fireEvent.click(formulas[1]!);
    const input = screen.getByDisplayValue('a+b');
    expect(input).toHaveFocus();
    fireEvent.change(input, { target: { value: 'a+b=c' } });
    expect(source('.sn-math-block')).toBe('a+b=c');
    fireEvent.keyDown(input, { key: 'Escape' });
    expect(source('.sn-math-block')).toBe('a+b');
  });

  it('defaults to read mode, renders blocks, and emits outline headings', async () => {
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());
    const onOutlineChange = vi.fn();

    renderEditor({ onOutlineChange });

    expect(await screen.findByText('Hello SharpNote')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Edit' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();

    await waitFor(() => {
      expect(onOutlineChange).toHaveBeenCalledWith([
        { id: '00000000-0000-0000-0000-000000000001', level: 2, text: 'Overview' },
      ]);
    });
  });

  it('autosaves by account and page, restores and clears on save', async () => {
    const user = userEvent.setup();
    vi.spyOn(auth, 'useAuth').mockReturnValue({
      user: {
        id: 'u1',
        userName: 'rio',
        displayName: 'Rio',
        email: 'rio@example.com',
        createdAtUtc: '',
      },
      sessionId: 'session',
      isAuthenticated: true,
      status: 'authenticated',
      error: null,
    });
    const get = vi.spyOn(storage, 'getDraft').mockResolvedValue(null);
    const put = vi.spyOn(storage, 'putDraft').mockResolvedValue();
    const remove = vi.spyOn(storage, 'deleteDraft').mockResolvedValue();
    const blocks = makeBlocks();
    blocks[1]!.type = 'code';
    blocks[1]!.content = { code: 'x', language: 'python', caption: null };
    vi.spyOn(blockApi, 'list').mockResolvedValue(blocks);
    const save = vi
      .spyOn(blockApi, 'applyBatch')
      .mockResolvedValue({ results: [], pageUpdatedAtUtc: '' });
    const first = renderEditor();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    await user.selectOptions(screen.getByLabelText('Language'), 'typescript');
    await waitFor(() => expect(put).toHaveBeenCalled(), { timeout: 2000 });
    const draft = put.mock.calls[0]![0];
    expect(draft).toMatchObject({ userId: 'u1', pageId: 'page-1' });
    first.unmount();
    get.mockResolvedValue(draft);
    renderEditor();
    await user.click(await screen.findByText('Restore draft'));
    expect(screen.getByLabelText('Language')).toHaveValue('typescript');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(remove).toHaveBeenCalledWith('u1', 'page-1'));
    expect(save).toHaveBeenCalledOnce();
  });

  it('blocks conflicting restores and requires confirmation before deleting a draft', async () => {
    const user = userEvent.setup();
    vi.spyOn(auth, 'useAuth').mockReturnValue({
      user: {
        id: 'u1',
        userName: 'rio',
        displayName: 'Rio',
        email: 'rio@example.com',
        createdAtUtc: '',
      },
      sessionId: 'session',
      isAuthenticated: true,
      status: 'authenticated',
      error: null,
    });
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());
    vi.spyOn(storage, 'getDraft').mockResolvedValue({
      userId: 'u1',
      pageId: 'page-1',
      baseline: '[]',
      content: '{}',
      updatedAt: Date.now(),
    });
    const remove = vi.spyOn(storage, 'deleteDraft').mockResolvedValue();
    renderEditor();
    expect(await screen.findByText(/page has changed/)).toBeInTheDocument();
    expect(screen.queryByText('Restore draft')).toBeNull();
    expect(await downloadDraft(user, 'getting-started.draft.json')).toBe('{}');
    await user.click(screen.getByText('Discard draft'));
    expect(remove).not.toHaveBeenCalled();
    await user.click(screen.getByText('Discard changes'));
    expect(remove).toHaveBeenCalledWith('u1', 'page-1');
    expect(screen.getByText('Hello SharpNote')).toBeInTheDocument();
  });

  it('renders custom emptyContentFallback when provided and page has no blocks', async () => {
    vi.spyOn(blockApi, 'list').mockResolvedValue([]);
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={client}>
        <PageEditor
          page={makePage()}
          accessCode={null}
          canWrite={true}
          emptyContentFallback={<div>Child directory</div>}
          onPageUpdated={vi.fn()}
          onOutlineChange={vi.fn()}
        />
      </QueryClientProvider>,
    );

    expect(await screen.findByText('Child directory')).toBeInTheDocument();
    expect(screen.queryByText('This page is empty.')).not.toBeInTheDocument();
  });

  it('enters edit mode, saves, and returns to read mode', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());
    const applyBatchSpy = vi.spyOn(blockApi, 'applyBatch').mockResolvedValue({
      results: [],
      pageUpdatedAtUtc: '2026-01-01T00:00:00Z',
    });
    const onPageUpdated = vi.fn();

    renderEditor({ onPageUpdated });

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => {
      expect(onPageUpdated).toHaveBeenCalled();
    });
    expect(applyBatchSpy).not.toHaveBeenCalled();
    expect(await screen.findByRole('button', { name: 'Edit' })).toBeInTheDocument();
  });

  it('keeps undo and redo within one editing session after a refresh or discard', async () => {
    const user = userEvent.setup();
    const latest = makeBlocks();
    latest[1] = { ...latest[1]!, version: 2, content: { spans: [{ text: 'Remote edit' }] } };
    vi.spyOn(blockApi, 'list').mockResolvedValueOnce(makeBlocks()).mockResolvedValue(latest);
    const { container } = renderEditor();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('Remote edit');
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const { editor } = container.querySelector<HTMLElement & { editor: Editor }>('.ProseMirror')!;
    expect(editor.can().undo()).toBe(false);
    act(() => {
      editor.commands.insertContent('local');
      expect(editor.commands.undo()).toBe(true);
      expect(editor.commands.redo()).toBe(true);
    });
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(await screen.findByRole('button', { name: 'Discard changes' }));
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    expect(editor.can().undo()).toBe(false);
    expect(editor.can().redo()).toBe(false);
    expect(editor.getText()).toContain('Remote edit');
    expect(editor.getText()).not.toContain('local');
  });

  it('measures a selection once and refreshes formatting without a selection change', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());
    const { container } = renderEditor();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const { editor } = container.querySelector<HTMLElement & { editor: Editor }>('.ProseMirror')!;
    const coords = vi.spyOn(editor.view, 'coordsAtPos').mockReturnValue(new DOMRect(0, 80, 40, 20));
    act(() => {
      editor.commands.setTextSelection({ from: 1, to: 5 });
    });
    expect(coords).toHaveBeenCalledTimes(2);
    const bold = screen.getByRole('button', { name: 'Bold' });
    expect(bold).toHaveAttribute('aria-pressed', 'false');
    act(() => {
      editor.commands.toggleBold();
    });
    expect(bold).toHaveAttribute('aria-pressed', 'true');
    act(() => {
      editor.commands.setTextSelection(5);
    });
    expect(bold).not.toBeInTheDocument();
  });

  it('finds the last block without measuring every sibling and drops it before the first', async () => {
    const user = userEvent.setup();
    const blocks = Array.from({ length: 128 }, (_, index): BlockResponse => ({
      id: crypto.randomUUID(),
      type: 'paragraph',
      parentBlockId: null,
      content: { spans: [{ text: `Block ${index}` }] },
      version: 1,
    }));
    vi.spyOn(blockApi, 'list').mockResolvedValue(blocks);
    const { container } = renderEditor();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const canvas = container.querySelector<HTMLElement>('.sn-editor')!;
    const documentRoot = canvas.querySelector<HTMLElement>('.ProseMirror')!;
    let reads = 0;
    Array.from(documentRoot.children).forEach((node, index) => {
      vi.spyOn(node, 'getBoundingClientRect').mockImplementation(() => {
        reads++;
        return new DOMRect(0, index * 40, 300, 30);
      });
    });

    fireEvent.mouseMove(canvas, { clientY: 127 * 40 + 10 });
    const handle = canvas.querySelector<HTMLElement>('[data-block-drag-handle]')!;
    expect(handle.style.top).toBe(`${127 * 40 + 3}px`);
    expect(reads).toBeLessThan(16);
    const dataTransfer = { setData: vi.fn() };
    fireEvent.dragStart(handle.querySelector('button')!, { dataTransfer });
    expect(dataTransfer.setData).toHaveBeenCalledWith('text/plain', '127');
    fireEvent(canvas, new MouseEvent('dragover', { clientY: 5, bubbles: true, cancelable: true }));
    fireEvent.drop(canvas);
    expect(documentRoot.firstElementChild).toHaveAttribute('data-block-id', blocks[127]!.id);
    expect(documentRoot.childElementCount).toBe(128);
  });

  it('ignores folded paragraphs when locating the next visible heading', async () => {
    const user = userEvent.setup();
    const blocks = makeBlocks();
    blocks.push({ ...blocks[0]!, id: crypto.randomUUID() });
    vi.spyOn(blockApi, 'list').mockResolvedValue(blocks);
    const { container } = renderEditor();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const canvas = container.querySelector<HTMLElement>('.sn-editor')!;
    fireEvent.click(canvas.querySelector('.sn-heading-fold-btn')!);
    const children = canvas.querySelector('.ProseMirror')!.children;
    expect(children[1]).toHaveClass('sn-heading-folded-child');
    vi.spyOn(children[0]!, 'getBoundingClientRect').mockReturnValue(new DOMRect(0, -60, 300, 30));
    vi.spyOn(children[2]!, 'getBoundingClientRect').mockReturnValue(new DOMRect(0, -5, 300, 30));
    fireEvent.mouseMove(canvas, { clientY: 2 });
    expect(canvas.querySelector<HTMLElement>('[data-block-drag-handle]')?.style.top).toBe('-2px');
  });

  it('handles empty pages without throwing when entering edit mode', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue([]);

    renderEditor();

    expect(await screen.findByText('This page is empty.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Edit' }));
    expect(screen.getByRole('button', { name: 'Save' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
  });

  it('keeps 501 operations local, downloads the latest edits and retries 500 in one batch', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue([]);
    const save = vi
      .spyOn(blockApi, 'applyBatch')
      .mockResolvedValue({ results: [], pageUpdatedAtUtc: '' });
    const { container } = renderEditor();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const { editor } = container.querySelector<HTMLElement & { editor: Editor }>('.ProseMirror')!;
    const content = Array.from({ length: 501 }, (_, i) => ({
      type: 'paragraph',
      attrs: { blockId: crypto.randomUUID() },
      content: [{ type: 'text', text: `Line ${i + 1}` }],
    }));
    act(() => {
      editor.commands.setContent({ type: 'doc', content });
    });
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(/501 operations.*limit is 500/);
    expect(save).not.toHaveBeenCalled();
    expect(editor.isEditable).toBe(true);
    expect(screen.queryByRole('button', { name: 'Reload latest' })).toBeNull();

    act(() => {
      editor.view.dispatch(editor.state.tr.insertText('Newest edit: ', 1));
    });
    const draft = await downloadDraft(user);
    const parsedDraft = JSON.parse(draft) as { schemaVersion: number; blocks: unknown[] };
    expect(parsedDraft.schemaVersion).toBe(1);
    expect(parsedDraft.blocks).toHaveLength(501);
    expect(draft).toContain('Newest edit: Line 1');
    expect(draft).toContain('Line 501');
    expect(save).not.toHaveBeenCalled();

    act(() => {
      const { doc, tr } = editor.state;
      tr.delete(doc.content.size - doc.lastChild!.nodeSize, doc.content.size);
      editor.view.dispatch(tr);
    });
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(save).toHaveBeenCalledOnce());
    expect(save.mock.calls[0]![1].ops).toHaveLength(500);
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('preserves edit mode when toggling UI language', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());

    renderEditor();

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    expect(screen.getByRole('button', { name: 'Save' })).toBeInTheDocument();

    useI18nStore.getState().toggle();

    expect(await screen.findByRole('button', { name: '保存' })).toBeInTheDocument();
    expect(screen.getByText('Hello SharpNote')).toBeInTheDocument();
  });

  it.each(['block_not_found', 'block_parent_not_found', 'block_after_not_found'])(
    'offers draft recovery when a save target disappeared: %s',
    async (code) => {
      const user = userEvent.setup();
      vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());
      vi.spyOn(blockApi, 'applyBatch').mockRejectedValueOnce(
        new HttpError(404, 'Not Found', '/api/pages/page-1/blocks/batch', { code }),
      );
      const { container } = renderEditor();
      await user.click(await screen.findByRole('button', { name: 'Edit' }));
      const { editor } = container.querySelector<HTMLElement & { editor: Editor }>('.ProseMirror')!;
      act(() => {
        editor.commands.insertContent('local edit');
      });
      await user.click(screen.getByRole('button', { name: 'Save' }));
      expect(await screen.findByRole('button', { name: 'Reload latest' })).toBeEnabled();
      expect(await downloadDraft(user)).toContain('local edit');
      expect(editor.isEditable).toBe(true);
    },
  );

  it('keeps the editor mounted and preserves draft when conflict reload fails', async () => {
    const user = userEvent.setup();
    const listSpy = vi
      .spyOn(blockApi, 'list')
      .mockResolvedValueOnce(makeBlocks())
      .mockRejectedValueOnce(new HttpError(500, 'Server Error', '/api/pages/page-1/blocks', null));

    vi.spyOn(blockApi, 'applyBatch').mockRejectedValueOnce(
      new HttpError(409, 'Conflict', '/api/pages/page-1/blocks/batch', {
        code: 'block_version_conflict',
      }),
    );

    const blocksWithCode: BlockResponse[] = [
      ...makeBlocks(),
      {
        id: '00000000-0000-0000-0000-000000000003',
        parentBlockId: null,
        type: 'code',
        content: { code: 'x = 1', language: 'python', caption: null },
        version: 2,
      },
    ];
    listSpy.mockReset();
    listSpy
      .mockResolvedValueOnce(blocksWithCode)
      .mockRejectedValueOnce(new HttpError(500, 'Server Error', '/api/pages/page-1/blocks', null));

    renderEditor();

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const langSelect = screen.getByLabelText('Language');
    await user.selectOptions(langSelect, 'typescript');

    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('button', { name: 'Reload latest' })).toBeInTheDocument();
    const conflictDraft = await downloadDraft(user);
    expect(JSON.parse(conflictDraft)).toMatchObject({ schemaVersion: 1 });
    expect(conflictDraft).toContain('typescript');

    await user.click(screen.getByRole('button', { name: 'Reload latest' }));
    expect(screen.getByText('Reload latest version?')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Keep editing' }));
    expect(screen.queryByText('Reload latest version?')).not.toBeInTheDocument();
    expect(listSpy).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: 'Reload latest' }));
    await user.click(screen.getByRole('button', { name: 'Discard and reload' }));

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Save' })).toBeInTheDocument();
    });
    expect(screen.getByLabelText('Language')).toHaveValue('typescript');
    expect(screen.getByRole('button', { name: 'Reload latest' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Download draft' })).toBeInTheDocument();
  });

  it('locks editing and saving while conflict reload is in flight', async () => {
    const user = userEvent.setup();
    const blocksWithCode: BlockResponse[] = [
      ...makeBlocks(),
      {
        id: '00000000-0000-0000-0000-000000000003',
        parentBlockId: null,
        type: 'code',
        content: { code: 'x = 1', language: 'python', caption: null },
        version: 2,
      },
    ];

    let resolveReload!: (value: BlockResponse[]) => void;
    const pendingReload = new Promise<BlockResponse[]>((resolve) => {
      resolveReload = resolve;
    });

    vi.spyOn(blockApi, 'list')
      .mockResolvedValueOnce(blocksWithCode)
      .mockReturnValueOnce(pendingReload);

    vi.spyOn(blockApi, 'applyBatch').mockRejectedValueOnce(
      new HttpError(409, 'Conflict', '/api/pages/page-1/blocks/batch', {
        code: 'block_version_conflict',
      }),
    );

    renderEditor();

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    await user.selectOptions(screen.getByLabelText('Language'), 'typescript');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await user.click(await screen.findByRole('button', { name: 'Reload latest' }));
    await user.click(screen.getByRole('button', { name: 'Discard and reload' }));

    expect(screen.getByRole('button', { name: 'Discard and reload' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Keep editing' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Saving…' })).toBeDisabled();

    resolveReload(makeBlocks());
    expect(await screen.findByRole('button', { name: 'Edit' })).toBeInTheDocument();
  });

  it('hides cached blocks when the server rejects access with 404', async () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    client.setQueryData(['pages', 'nb-1', 'blocks', 'page-1', 0], makeBlocks());

    vi.spyOn(blockApi, 'list').mockRejectedValueOnce(
      new HttpError(404, 'Not Found', '/api/pages/page-1/blocks', { code: 'page_not_found' }),
    );

    render(
      <QueryClientProvider client={client}>
        <PageEditor
          page={makePage()}
          accessCode={null}
          canWrite={true}
          onPageUpdated={vi.fn()}
          onOutlineChange={vi.fn()}
        />
      </QueryClientProvider>,
    );

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    expect(screen.queryByText('Hello SharpNote')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Edit' })).not.toBeInTheDocument();
  });

  it('disables editing while cached blocks are still verifying with the server', async () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    client.setQueryData(['pages', 'nb-1', 'blocks', 'page-1', 0], makeBlocks());

    let resolveList!: (value: BlockResponse[]) => void;
    vi.spyOn(blockApi, 'list').mockReturnValueOnce(
      new Promise<BlockResponse[]>((resolve) => {
        resolveList = resolve;
      }),
    );

    render(
      <QueryClientProvider client={client}>
        <PageEditor
          page={makePage()}
          accessCode={null}
          canWrite={true}
          onPageUpdated={vi.fn()}
          onOutlineChange={vi.fn()}
        />
      </QueryClientProvider>,
    );

    expect(await screen.findByText('Hello SharpNote')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Edit' })).not.toBeInTheDocument();

    resolveList(makeBlocks());
    expect(await screen.findByRole('button', { name: 'Edit' })).toBeInTheDocument();
  });

  it('keeps cached blocks hidden when retry fails with a network error after 404', async () => {
    const user = userEvent.setup();
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    client.setQueryData(['pages', 'nb-1', 'blocks', 'page-1', 0], makeBlocks());

    vi.spyOn(blockApi, 'list')
      .mockRejectedValueOnce(
        new HttpError(404, 'Not Found', '/api/pages/page-1/blocks', { code: 'page_not_found' }),
      )
      .mockRejectedValueOnce(new Error('Network offline'));

    render(
      <QueryClientProvider client={client}>
        <PageEditor
          page={makePage()}
          accessCode={null}
          canWrite={true}
          onPageUpdated={vi.fn()}
          onOutlineChange={vi.fn()}
        />
      </QueryClientProvider>,
    );

    const retryButton = await screen.findByRole('button', { name: 'Retry' });
    expect(screen.queryByText('Hello SharpNote')).not.toBeInTheDocument();

    await user.click(retryButton);
    await waitFor(() => {
      expect(screen.getByRole('alert')).toBeInTheDocument();
    });
    expect(screen.queryByText('Hello SharpNote')).not.toBeInTheDocument();
  });

  it('keeps the Markdown import modal mounted and preserves pasted input after a failed import', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());
    vi.spyOn(blockApi, 'importMarkdown').mockRejectedValueOnce(
      new HttpError(400, 'Bad Request', '/api/pages/page-1/markdown', {
        code: 'block_payload_invalid',
      }),
    );

    renderEditor();
    await user.click(await screen.findByRole('button', { name: 'Page actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Import Markdown' }));

    const textarea = screen.getByLabelText('Markdown content');
    await user.type(textarea, '# Preserved Heading');
    await user.click(screen.getByRole('button', { name: 'Import' }));

    await waitFor(() => {
      expect(screen.getByRole('alert')).toBeInTheDocument();
    });
    expect(screen.getByLabelText('Markdown content')).toHaveValue('# Preserved Heading');
  });

  it('sends update op with baseVersion when a block attribute is edited and saved', async () => {
    const user = userEvent.setup();
    const initial: BlockResponse[] = [
      {
        id: '00000000-0000-0000-0000-000000000003',
        parentBlockId: null,
        type: 'code',
        content: { code: 'let a = 1;', language: 'javascript', caption: null },
        version: 5,
      },
      {
        id: '00000000-0000-0000-0000-000000000004',
        parentBlockId: null,
        type: 'paragraph',
        content: { spans: [{ text: 'End' }] },
        version: 1,
      },
    ];
    vi.spyOn(blockApi, 'list').mockResolvedValue(initial);
    const applyBatchSpy = vi.spyOn(blockApi, 'applyBatch').mockResolvedValue({
      results: [],
      pageUpdatedAtUtc: '2026-01-02T00:00:00Z',
    });

    renderEditor();

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    await user.selectOptions(screen.getByLabelText('Language'), 'typescript');
    await user.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => {
      expect(applyBatchSpy).toHaveBeenCalledWith('page-1', {
        ops: [
          {
            op: 'update',
            blockId: '00000000-0000-0000-0000-000000000003',
            content: { code: 'let a = 1;', language: 'typescript' },
            baseVersion: 5,
          },
        ],
      });
    });
  });

  it('opens an inline popover when clicking a footnoteRef in read mode', async () => {
    vi.spyOn(blockApi, 'list').mockResolvedValue([
      {
        id: '00000000-0000-0000-0000-000000000010',
        parentBlockId: null,
        type: 'paragraph',
        content: {
          spans: [
            { text: 'Claim' },
            { text: '1', marks: [{ kind: 'footnoteRef', id: 'fn1' }] },
          ],
        },
        version: 1,
      },
      {
        id: '00000000-0000-0000-0000-000000000011',
        parentBlockId: null,
        type: 'footnote',
        content: {
          identifier: 'fn1',
          spans: [{ text: 'Supporting source note' }],
        },
        version: 1,
      },
    ]);

    renderEditor({ canWrite: false });
    const refEl = await screen.findByText('1');
    fireEvent.click(refEl);

    const dialog = await screen.findByRole('dialog');
    expect(dialog).toHaveTextContent('[^fn1]');
    expect(dialog).toHaveTextContent('Supporting source note');
  });

  it('applies the selected document font size to the editor container', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());
    const { container } = renderEditor({ canWrite: false });

    await screen.findByText('Hello SharpNote');
    const editorEl = container.querySelector('.sn-editor');
    expect(editorEl).toHaveAttribute('data-font-size', 'md');

    await user.click(screen.getByRole('button', { name: 'Font size' }));
    await user.click(screen.getByRole('menuitemradio', { name: 'Extra large' }));
    expect(editorEl).toHaveAttribute('data-font-size', 'xl');
  });

  it('blocks saving while a media upload is in flight and saves after it completes', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue([
      {
        id: '00000000-0000-0000-0000-000000000020',
        parentBlockId: null,
        type: 'image',
        content: { url: 'https://example.com/old.png', alt: 'Old', caption: null },
        version: 1,
      },
      {
        id: '00000000-0000-0000-0000-000000000029',
        parentBlockId: null,
        type: 'paragraph',
        content: { spans: [{ text: 'End' }] },
        version: 1,
      },
    ]);
    const applyBatchSpy = vi.spyOn(blockApi, 'applyBatch').mockResolvedValue({
      results: [],
      pageUpdatedAtUtc: '2026-01-02T00:00:00Z',
    });

    let resolveUpload!: (value: Awaited<ReturnType<typeof mediaApi.upload>>) => void;
    const uploadSpy = vi.spyOn(mediaApi, 'upload').mockImplementation(
      () =>
        new Promise((resolve) => {
          resolveUpload = resolve;
        }),
    );

    const { container } = renderEditor();

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    await user.click(screen.getByRole('button', { name: 'Edit image' }));

    const fileInput = container.querySelector<HTMLInputElement>('input[type="file"]');
    expect(fileInput).not.toBeNull();
    const file = new File(['png-bytes'], 'fresh.png', { type: 'image/png' });
    fireEvent.change(fileInput!, { target: { files: [file] } });

    await waitFor(() => {
      expect(uploadSpy).toHaveBeenCalledWith(file, 'image', 'nb-1');
    });

    const savingBtn = screen.getByRole('button', { name: 'Saving…' });
    expect(savingBtn).toBeDisabled();
    fireEvent.keyDown(window, { key: 's', ctrlKey: true });
    expect(applyBatchSpy).not.toHaveBeenCalled();

    act(() => {
      resolveUpload({
        id: 'media-1',
        kind: 'image',
        url: '/api/media/media-1',
        fileName: 'fresh.png',
        contentType: 'image/png',
        sizeBytes: 9,
        createdAtUtc: '2026-01-02T00:00:00Z',
      });
    });

    const saveBtn = await screen.findByRole('button', { name: 'Save' });
    expect(saveBtn).toBeEnabled();
    await user.click(saveBtn);

    await waitFor(() => {
      expect(applyBatchSpy).toHaveBeenCalledWith('page-1', {
        ops: [
          {
            op: 'update',
            blockId: '00000000-0000-0000-0000-000000000020',
            content: { url: '/api/media/media-1', alt: 'Old' },
            baseVersion: 1,
          },
        ],
      });
    });
  });

  it('tracks uncommitted image caption edits as dirty and prompts before discarding or leaving', async () => {
    const user = userEvent.setup();
    const onDirtyChange = vi.fn();
    vi.spyOn(blockApi, 'list').mockResolvedValue([
      {
        id: '00000000-0000-0000-0000-000000000021',
        parentBlockId: null,
        type: 'image',
        content: { url: 'https://example.com/pic.png', alt: 'Pic', caption: 'Initial' },
        version: 1,
      },
    ]);

    renderEditor({ onDirtyChange });

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    await user.click(screen.getByRole('button', { name: 'Edit image' }));

    const captionInput = screen.getByLabelText('Caption (optional)');
    await user.clear(captionInput);
    await user.type(captionInput, 'Updated caption');

    await waitFor(() => {
      expect(onDirtyChange).toHaveBeenLastCalledWith(true);
    });

    const unloadEvent = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(unloadEvent);
    expect(unloadEvent.defaultPrevented).toBe(true);

    const cancelButtons = screen.getAllByRole('button', { name: 'Cancel' });
    await user.click(cancelButtons[0]!);

    expect(await screen.findByRole('dialog')).toBeInTheDocument();
  });

  it('surfaces subtitle upload errors without corrupting audio state and allows retrying', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue([
      {
        id: '00000000-0000-0000-0000-000000000022',
        parentBlockId: null,
        type: 'audio',
        content: {
          url: 'https://example.com/lesson.mp3',
          title: 'Lesson 1',
          subtitleUrl: null,
          caption: null,
        },
        version: 2,
      },
    ]);

    const uploadSpy = vi
      .spyOn(mediaApi, 'upload')
      .mockRejectedValueOnce(new HttpError(503, 'Service Unavailable', '/api/media', null))
      .mockResolvedValueOnce({
        id: 'sub-1',
        kind: 'subtitle',
        url: '/api/media/sub-1',
        fileName: 'lesson.vtt',
        contentType: 'text/vtt',
        sizeBytes: 32,
        createdAtUtc: '2026-01-02T00:00:00Z',
      });

    const { container } = renderEditor();

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    await user.click(screen.getByRole('button', { name: 'Edit' }));

    const fileInputs = container.querySelectorAll<HTMLInputElement>('input[type="file"]');
    const subtitleInput = fileInputs[1];
    expect(subtitleInput).toBeDefined();

    const vtt = new File(['WEBVTT\n\n00:00.000 --> 00:01.000\nHi'], 'lesson.vtt', {
      type: 'text/vtt',
    });
    fireEvent.change(subtitleInput!, { target: { files: [vtt] } });

    await waitFor(() => {
      expect(uploadSpy).toHaveBeenCalledTimes(1);
    });
    expect(screen.getByRole('button', { name: 'Upload subtitle (.srt / .vtt)' })).toBeEnabled();
    expect(screen.getByLabelText('Subtitle URL (optional)')).toHaveValue('');
    expect(screen.getByLabelText('Audio URL')).toHaveValue('https://example.com/lesson.mp3');
    expect(container.querySelector('.text-danger')).not.toBeNull();

    fireEvent.change(subtitleInput!, { target: { files: [vtt] } });

    await waitFor(() => {
      expect(screen.getByLabelText('Subtitle URL (optional)')).toHaveValue('/api/media/sub-1');
    });
    expect(container.querySelector('.text-danger')).toBeNull();
  });

  it('closes the slash command menu on blur and does not intercept keyboard input while unfocused', async () => {
    const user = userEvent.setup();
    HTMLElement.prototype.scrollIntoView = vi.fn();
    vi.spyOn(blockApi, 'list').mockResolvedValue([
      {
        id: '00000000-0000-0000-0000-000000000023',
        parentBlockId: null,
        type: 'paragraph',
        content: { spans: [{ text: '' }] },
        version: 1,
      },
    ]);

    const { container } = renderEditor();

    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const proseMirror = container.querySelector<HTMLElement>('.ProseMirror');
    expect(proseMirror).not.toBeNull();

    const editor = (proseMirror as unknown as { editor?: Editor }).editor;
    expect(editor).toBeDefined();
    vi.spyOn(editor!.view, 'coordsAtPos').mockReturnValue({
      top: 10,
      bottom: 30,
      left: 10,
      right: 20,
    });

    act(() => {
      editor!.commands.focus('end');
      editor!.commands.insertContent('/');
    });

    expect(await screen.findByRole('listbox')).toBeInTheDocument();

    act(() => {
      proseMirror!.dispatchEvent(new FocusEvent('blur', { bubbles: false }));
    });

    await waitFor(() => {
      expect(screen.queryByRole('listbox')).not.toBeInTheDocument();
    });

    const enterEvent = new KeyboardEvent('keydown', { key: 'Enter', cancelable: true });
    window.dispatchEvent(enterEvent);
    expect(enterEvent.defaultPrevented).toBe(false);
    expect(editor!.getText()).toContain('/');
  });
});
