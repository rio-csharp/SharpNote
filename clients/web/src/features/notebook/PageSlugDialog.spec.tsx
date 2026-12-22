import { render, screen } from '@testing-library/react';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { HttpError } from '@core/http/http-error';
import { PageSlugDialog } from './PageSlugDialog';

function renderDialog(error: unknown) {
  return render(
    <PageSlugDialog
      pageId="p-1"
      title="Guides"
      initialSlug="guides"
      pending={false}
      error={error}
      onSubmit={vi.fn()}
      onClose={vi.fn()}
    />,
  );
}

describe('PageSlugDialog', () => {
  beforeEach(() => {
    localStorage.clear();
    resetI18nStoreForTest();
  });

  it('uses the stable in-trash code instead of the English detail', () => {
    renderDialog(
      new HttpError(409, 'Conflict', '/api/pages/p-1/slug', {
        code: 'page_slug_taken_in_trash',
        detail: 'This URL slug is already reserved by a page in the trash.',
      }),
    );

    expect(screen.getByText(/already reserved by a page in the trash/i)).toBeInTheDocument();
  });

  it('does not infer the in-trash message from English detail alone', () => {
    renderDialog(
      new HttpError(409, 'Conflict', '/api/pages/p-1/slug', {
        code: 'page_slug_taken',
        detail: 'This URL slug is already reserved by a page in the trash.',
      }),
    );

    expect(
      screen.getByText(/already used by another page in this notebook/i),
    ).toBeInTheDocument();
  });
});
