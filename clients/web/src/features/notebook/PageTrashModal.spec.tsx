import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpError } from '@core/http/http-error';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { pageApi, type TrashedPageList } from '@core/pages/page-api';
import { createQueryClient } from '@core/query/query-client';
import { PageTrashModal } from './PageTrashModal';

const TRASH: TrashedPageList = {
  items: [
    {
      id: 'p-1',
      notebookId: 'nb-1',
      title: 'Guides',
      icon: '📚',
      slug: 'guides',
      descendantCount: 1,
      trashedAtUtc: '2026-01-04T00:00:00.123456Z',
    },
  ],
  page: 1,
  pageSize: 10,
  totalCount: 1,
  totalPages: 1,
};

function renderModal(queryClient = createQueryClient()) {
  render(
    <QueryClientProvider client={queryClient}>
      <PageTrashModal
        notebookId="nb-1"
        notebookTitle="Notes"
        onClose={vi.fn()}
        onRestored={vi.fn()}
      />
    </QueryClientProvider>,
  );
  return queryClient;
}

describe('PageTrashModal', () => {
  beforeEach(() => {
    localStorage.clear();
    resetI18nStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('keeps the captured confirmation after a transient network failure for manual retry', async () => {
    vi.spyOn(pageApi, 'listTrash').mockResolvedValue(TRASH);
    const deleteSpy = vi
      .spyOn(pageApi, 'delete')
      .mockRejectedValueOnce(new HttpError(0, 'Network error', '/api/pages/p-1', null))
      .mockResolvedValueOnce(undefined);

    const user = userEvent.setup();
    renderModal();

    await screen.findByText('Guides');
    await user.click(screen.getByRole('button', { name: 'Delete forever' }));
    await user.click(screen.getByRole('button', { name: 'Confirm' }));

    expect(await screen.findByText(/cannot reach the server/i)).toBeInTheDocument();
    expect(screen.getByText(/permanently delete this page and its 1 subpage\?/i)).toBeInTheDocument();
    expect(deleteSpy).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: 'Confirm' }));
    await waitFor(() => expect(deleteSpy).toHaveBeenCalledTimes(2));
    expect(deleteSpy).toHaveBeenLastCalledWith('p-1', '2026-01-04T00:00:00.123456Z');
  });

  it('dismisses the prompt and refreshes trash on a stale entry conflict', async () => {
    const listSpy = vi.spyOn(pageApi, 'listTrash').mockResolvedValue(TRASH);
    vi.spyOn(pageApi, 'delete').mockRejectedValueOnce(
      new HttpError(409, 'Conflict', '/api/pages/p-1', {
        code: 'page_trash_entry_changed',
        detail: 'The entry changed.',
      }),
    );

    const user = userEvent.setup();
    renderModal();

    await screen.findByText('Guides');
    await user.click(screen.getByRole('button', { name: 'Delete forever' }));
    await user.click(screen.getByRole('button', { name: 'Confirm' }));

    expect(await screen.findByText(/trash entry has changed/i)).toBeInTheDocument();
    expect(
      screen.queryByText(/permanently delete this page and its 1 subpage\?/i),
    ).not.toBeInTheDocument();
    await waitFor(() => expect(listSpy).toHaveBeenCalledTimes(2));
  });
});
