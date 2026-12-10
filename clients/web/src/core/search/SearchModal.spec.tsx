import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { createQueryClient } from '@core/query/query-client';
import { searchApi, type SearchNoteHit } from './search-api';
import { SearchModal } from './SearchModal';

const HIT: SearchNoteHit = {
  notebookId: 'nb-1',
  notebookTitle: 'Engineering',
  notebookSlug: 'engineering',
  ownerUserName: 'rio',
  pageId: 'page-1',
  pageSlug: 'architecture',
  pageTitle: 'System Architecture',
  pageKind: 'document',
  isArchived: false,
  blockId: 'block-42',
  blockType: 'paragraph',
  snippet: 'SharpNote supports full-text search across blocks.',
  updatedAtUtc: '2026-12-10T00:00:00Z',
};

describe('SearchModal', () => {
  beforeEach(() => {
    localStorage.clear();
    resetI18nStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('searches current notebook by default, switches to all notebooks, and selects a hit', async () => {
    const searchSpy = vi.spyOn(searchApi, 'search').mockResolvedValue({ items: [HIT] });
    const onSelectHit = vi.fn();
    const user = userEvent.setup();

    render(
      <QueryClientProvider client={createQueryClient()}>
        <SearchModal
          currentNotebook={{ id: 'nb-1', title: 'Engineering' }}
          accessCode={null}
          canSearchAll
          onSelectHit={onSelectHit}
          onClose={vi.fn()}
        />
      </QueryClientProvider>,
    );

    const input = screen.getByRole('searchbox');
    await user.type(input, 'full-text');

    await waitFor(() => {
      expect(searchSpy).toHaveBeenCalledWith(
        expect.objectContaining({
          query: 'full-text',
          notebookId: 'nb-1',
          includeArchived: false,
        }),
      );
    });

    await screen.findByRole('button', { name: /System Architecture/i });
    await user.click(screen.getByRole('radio', { name: 'All notebooks' }));

    await waitFor(() => {
      expect(searchSpy).toHaveBeenCalledWith(
        expect.objectContaining({
          query: 'full-text',
          notebookId: null,
        }),
      );
    });

    const refreshedOption = await screen.findByRole('button', { name: /System Architecture/i });
    await user.click(refreshedOption);
    expect(onSelectHit).toHaveBeenCalledWith(HIT);
  });

  it('ignores Enter while input changes are still debouncing', async () => {
    vi.spyOn(searchApi, 'search').mockResolvedValue({ items: [HIT] });
    const onSelectHit = vi.fn();
    const user = userEvent.setup();

    render(
      <QueryClientProvider client={createQueryClient()}>
        <SearchModal
          currentNotebook={{ id: 'nb-1', title: 'Engineering' }}
          accessCode={null}
          canSearchAll
          onSelectHit={onSelectHit}
          onClose={vi.fn()}
        />
      </QueryClientProvider>,
    );

    const input = screen.getByRole('searchbox');
    await user.type(input, 'full-text');
    await screen.findByRole('button', { name: /System Architecture/i });

    await user.type(input, 'x{Enter}');
    expect(onSelectHit).not.toHaveBeenCalled();
  });
});
