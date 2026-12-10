import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { blockApi, type BlockResponse } from '@core/blocks/block-api';
import { HttpError } from '@core/http/http-error';
import { resetI18nStoreForTest, useI18nStore } from '@core/i18n/translator';
import type { PageDetail } from '@core/pages/page-api';
import { PageEditor } from './PageEditor';

function makePage(overrides?: Partial<PageDetail>): PageDetail {
  return {
    id: 'page-1',
    notebookId: 'nb-1',
    parentId: null,
    kind: 'document',
    title: 'Getting Started',
    slug: 'getting-started',
    sortKey: 'a0',
    isArchived: false,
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
      content: { level: 2, spans: [{ text: 'Overview', marks: [] }] },
      sortKey: 'a0',
      version: 1,
      createdAtUtc: '2026-01-01T00:00:00Z',
      updatedAtUtc: '2026-01-01T00:00:00Z',
    },
    {
      id: '00000000-0000-0000-0000-000000000002',
      parentBlockId: null,
      type: 'paragraph',
      content: { spans: [{ text: 'Hello SharpNote', marks: [] }] },
      sortKey: 'a1',
      version: 1,
      createdAtUtc: '2026-01-01T00:00:00Z',
      updatedAtUtc: '2026-01-01T00:00:00Z',
    },
  ];
}

function renderEditor(props?: {
  page?: PageDetail;
  canWrite?: boolean;
  onPageUpdated?: () => void;
  onOutlineChange?: (items: { id: string; level: number; text: string }[]) => void;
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
      />
    </QueryClientProvider>,
  );
}

describe('PageEditor', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
    resetI18nStoreForTest();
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

  it('locks archived pages in read-only mode', async () => {
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());

    renderEditor({ page: makePage({ isArchived: true }), canWrite: true });

    expect(await screen.findByText('Archived (read-only)')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Edit' })).not.toBeInTheDocument();
  });

  it('enters edit mode, saves, and returns to read mode', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue(makeBlocks());
    const applyBatchSpy = vi.spyOn(blockApi, 'applyBatch').mockResolvedValue({
      results: [],
      rekeyed: [],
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

  it('handles empty pages without throwing when entering edit mode', async () => {
    const user = userEvent.setup();
    vi.spyOn(blockApi, 'list').mockResolvedValue([]);

    renderEditor();

    expect(await screen.findByText('This page is empty.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Edit' }));
    expect(screen.getByRole('button', { name: 'Save' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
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
        sortKey: 'a2',
        version: 2,
        createdAtUtc: '2026-01-01T00:00:00Z',
        updatedAtUtc: '2026-01-01T00:00:00Z',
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

    await user.click(screen.getByRole('button', { name: 'Reload latest' }));

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Save' })).toBeInTheDocument();
    });
    expect(screen.getByLabelText('Language')).toHaveValue('typescript');
  });

  it('sends update op with baseVersion when a block attribute is edited and saved', async () => {
    const user = userEvent.setup();
    const initial: BlockResponse[] = [
      {
        id: '00000000-0000-0000-0000-000000000003',
        parentBlockId: null,
        type: 'code',
        content: { code: 'let a = 1;', language: 'javascript', caption: null },
        sortKey: 'a0',
        version: 5,
        createdAtUtc: '2026-01-01T00:00:00Z',
        updatedAtUtc: '2026-01-01T00:00:00Z',
      },
      {
        id: '00000000-0000-0000-0000-000000000004',
        parentBlockId: null,
        type: 'paragraph',
        content: { spans: [{ text: 'End', marks: [] }] },
        sortKey: 'a1',
        version: 1,
        createdAtUtc: '2026-01-01T00:00:00Z',
        updatedAtUtc: '2026-01-01T00:00:00Z',
      },
    ];
    vi.spyOn(blockApi, 'list').mockResolvedValue(initial);
    const applyBatchSpy = vi.spyOn(blockApi, 'applyBatch').mockResolvedValue({
      results: [],
      rekeyed: [],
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
});
