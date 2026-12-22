import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { AuthSessionResponse } from '@core/api';
import { useAuthStore } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { notebookApi, type AccessCodeStatus, type NotebookSummary } from '@core/notebooks/notebook-api';
import { createQueryClient } from '@core/query/query-client';
import { NotebookPanel } from './NotebookPanel';

const SESSION: AuthSessionResponse = {
  user: {
    id: '01930000-0000-7000-8000-000000000000',
    userName: 'rio',
    email: 'rio@example.com',
    displayName: 'Rio',
    createdAtUtc: '2026-11-22T00:00:00+00:00',
  },
  sessionId: 'sess-1',
  accessToken: 'access',
  accessTokenExpiresAtUtc: '2099-11-22T00:15:00+00:00',
  refreshToken: 'refresh',
  refreshTokenExpiresAtUtc: '2099-12-22T00:00:00+00:00',
};

const NOTEBOOK: NotebookSummary = {
  id: '01930000-0000-7000-8000-000000000001',
  ownerUserName: 'rio',
  ownerDisplayName: 'Rio',
  slug: 'notes',
  title: 'Notes',
  icon: '📘',
  visibility: 'private',
  lastActivityAtUtc: '2026-11-22T00:00:00+00:00',
  description: null,
};

function jsonResponse(data: unknown, status = 200): Response {
  const text = data === null || data === undefined ? '' : JSON.stringify(data);
  return new Response(text, {
    status,
    headers: text ? { 'Content-Type': 'application/json' } : undefined,
  });
}

describe('NotebookPanel', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionManager.resetForTest();
    resetI18nStoreForTest();
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('adds and revokes username-only shares without roles or pending states', async () => {
    let shared = true;
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url === `/api/notebooks/${NOTEBOOK.id}/shares` && (!init?.method || init.method === 'GET')) {
        return Promise.resolve(
          jsonResponse(
            shared
              ? [
                  {
                    notebookId: NOTEBOOK.id,
                    recipient: 'ada',
                    grantedAtUtc: '2026-11-22T00:00:00+00:00',
                  },
                ]
              : [],
          ),
        );
      }
      if (url === `/api/notebooks/${NOTEBOOK.id}/shares/revoke` && init?.method === 'POST') {
        shared = false;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url === `/api/notebooks/${NOTEBOOK.id}/shares` && init?.method === 'POST') {
        shared = true;
        return Promise.resolve(
          jsonResponse({
            notebookId: NOTEBOOK.id,
            recipient: 'lin',
            grantedAtUtc: '2026-11-23T00:00:00+00:00',
          }),
        );
      }
      return Promise.resolve(jsonResponse(null, 404));
    });

    const queryClient = createQueryClient();
    const user = userEvent.setup();
    render(
      <QueryClientProvider client={queryClient}>
        <NotebookPanel notebook={NOTEBOOK} mode="share" onClose={vi.fn()} onChanged={vi.fn()} />
      </QueryClientProvider>,
    );

    expect(await screen.findByText('ada')).toBeInTheDocument();
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument();
    expect(screen.queryByText(/pending/i)).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Remove' }));

    await waitFor(() => {
      expect(screen.getByText('Not shared with anyone yet.')).toBeInTheDocument();
    });

    expect(fetchSpy).toHaveBeenCalledWith(
      `/api/notebooks/${NOTEBOOK.id}/shares/revoke`,
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ recipient: 'ada' }),
      }),
    );

    await user.type(screen.getByLabelText('Username'), 'lin');
    await user.click(screen.getByRole('button', { name: 'Add' }));

    await waitFor(() => {
      expect(fetchSpy).toHaveBeenCalledWith(
        `/api/notebooks/${NOTEBOOK.id}/shares`,
        expect.objectContaining({
          method: 'POST',
          body: JSON.stringify({ recipient: 'lin' }),
        }),
      );
    });
  });

  it('shows broken-link warning when changing slug', async () => {
    const renameSpy = vi.spyOn(notebookApi, 'rename').mockResolvedValue({
      ...NOTEBOOK,
      slug: 'new-notes',
      createdAtUtc: '2026-11-22T00:00:00+00:00',
      updatedAtUtc: '2026-11-22T00:00:00+00:00',
    });
    const onRenamed = vi.fn();
    const user = userEvent.setup();

    render(
      <QueryClientProvider client={createQueryClient()}>
        <NotebookPanel
          notebook={NOTEBOOK}
          mode="slug"
          onClose={vi.fn()}
          onChanged={vi.fn()}
          onRenamed={onRenamed}
        />
      </QueryClientProvider>,
    );

    expect(screen.getByText(/Old links using the previous address will stop working/i)).toBeInTheDocument();

    const input = screen.getByLabelText('URL slug (optional)');
    await user.clear(input);
    await user.type(input, 'new-notes');
    await user.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => {
      expect(renameSpy).toHaveBeenCalledWith(NOTEBOOK.id, 'new-notes');
    });
    expect(onRenamed).toHaveBeenCalledWith('new-notes');
  });

  it('stops offering the issued code when the refreshed status reports it disabled', async () => {
    const off: AccessCodeStatus = { isEnabled: false, code: null, createdAtUtc: null, updatedAtUtc: null };
    let finish!: (status: AccessCodeStatus) => void;
    vi.spyOn(notebookApi, 'accessCodeStatus')
      .mockResolvedValueOnce(off)
      .mockImplementationOnce(() => new Promise((resolve) => { finish = resolve; }));
    vi.spyOn(notebookApi, 'issueAccessCode').mockResolvedValue({
      code: 'ABCD-EFGH-JKMN-PQRS',
      issuedAtUtc: '2026-11-22T00:00:00Z',
    });
    const user = userEvent.setup();
    render(
      <QueryClientProvider client={createQueryClient()}>
        <NotebookPanel notebook={NOTEBOOK} mode="code" onClose={vi.fn()} onChanged={vi.fn()} />
      </QueryClientProvider>,
    );
    await user.click(await screen.findByRole('button', { name: 'Enable link sharing' }));
    await screen.findByText('ABCD-EFGH-JKMN-PQRS');
    expect(screen.getByRole('button', { name: 'Copy code' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Copy link' })).toBeEnabled();
    finish(off);
    await screen.findByText('Share link and code are off');
    expect(screen.queryByText('ABCD-EFGH-JKMN-PQRS')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copy code' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copy link' })).not.toBeInTheDocument();
  });

  it('hides copy buttons when active code is unavailable and keeps Regenerate and Disable', async () => {
    vi.spyOn(notebookApi, 'accessCodeStatus').mockResolvedValue({
      isEnabled: true,
      code: null,
      createdAtUtc: '2026-11-22T00:00:00+00:00',
      updatedAtUtc: '2026-11-22T00:00:00+00:00',
    });

    render(
      <QueryClientProvider client={createQueryClient()}>
        <NotebookPanel notebook={NOTEBOOK} mode="code" onClose={vi.fn()} onChanged={vi.fn()} />
      </QueryClientProvider>,
    );

    expect(
      await screen.findByText(/active access code is unavailable and cannot be displayed/i),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copy code' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copy link' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Regenerate' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Disable' })).toBeEnabled();
  });

  it('clears the displayed access code immediately on disable and drops the cache on unmount', async () => {
    let enabled = true;
    vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url === `/api/notebooks/${NOTEBOOK.id}/access-code` && (!init?.method || init.method === 'GET')) {
        return Promise.resolve(
          jsonResponse(
            enabled
              ? {
                  isEnabled: true,
                  code: 'ABCD-EFGH-JKMN-PQRS',
                  createdAtUtc: '2026-11-22T00:00:00+00:00',
                  updatedAtUtc: '2026-11-22T00:00:00+00:00',
                }
              : {
                  isEnabled: false,
                  code: null,
                  createdAtUtc: null,
                  updatedAtUtc: null,
                },
          ),
        );
      }
      if (url === `/api/notebooks/${NOTEBOOK.id}/access-code` && init?.method === 'DELETE') {
        enabled = false;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      return Promise.resolve(jsonResponse(null, 404));
    });

    const queryClient = createQueryClient();
    const user = userEvent.setup();
    const view = render(
      <QueryClientProvider client={queryClient}>
        <NotebookPanel notebook={NOTEBOOK} mode="code" onClose={vi.fn()} onChanged={vi.fn()} />
      </QueryClientProvider>,
    );

    await waitFor(() => {
      expect(screen.getByText('ABCD-EFGH-JKMN-PQRS')).toBeInTheDocument();
    });

    await user.click(screen.getByRole('button', { name: 'Disable' }));

    await waitFor(() => {
      expect(screen.getByText('Share link and code are off')).toBeInTheDocument();
    });
    expect(screen.queryByText('ABCD-EFGH-JKMN-PQRS')).not.toBeInTheDocument();

    view.unmount();

    const cacheKey = ['notebooks', SESSION.user.id, NOTEBOOK.id, 'access-code'];
    await waitFor(() => {
      expect(queryClient.getQueryData(cacheKey)).toBeUndefined();
    });
  });

  it('copies the share link containing the access code hash fragment', async () => {
    const user = userEvent.setup();
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', {
      value: { writeText },
      configurable: true,
    });
    vi.spyOn(notebookApi, 'accessCodeStatus').mockResolvedValue({
      isEnabled: true,
      code: 'ABCD-EFGH-JKMN-PQRS',
      createdAtUtc: '2026-11-22T00:00:00+00:00',
      updatedAtUtc: '2026-11-22T00:00:00+00:00',
    });
    render(
      <QueryClientProvider client={createQueryClient()}>
        <NotebookPanel notebook={NOTEBOOK} mode="code" onClose={vi.fn()} onChanged={vi.fn()} />
      </QueryClientProvider>,
    );

    const copyLinkBtn = await screen.findByRole('button', { name: 'Copy link' });
    await user.click(copyLinkBtn);

    expect(writeText).toHaveBeenCalledWith(
      `${window.location.origin}/n/rio/notes#code=ABCD-EFGH-JKMN-PQRS`,
    );
  });
});
