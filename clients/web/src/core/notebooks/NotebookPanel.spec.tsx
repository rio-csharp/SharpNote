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
  visibility: 'private',
  updatedAtUtc: '2026-11-22T00:00:00+00:00',
  description: null,
  role: null,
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

  it('posts share revocations in the request body instead of the URL', async () => {
    let revoked = false;
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url === `/api/notebooks/${NOTEBOOK.id}/shares` && (!init?.method || init.method === 'GET')) {
        return Promise.resolve(
          jsonResponse(
            revoked
              ? []
              : [
                  {
                    recipient: 'ada@example.com',
                    role: 'read',
                    isPending: false,
                    createdAtUtc: '2026-11-22T00:00:00+00:00',
                  },
                ],
          ),
        );
      }
      if (url === `/api/notebooks/${NOTEBOOK.id}/shares/revoke` && init?.method === 'POST') {
        revoked = true;
        return Promise.resolve(new Response(null, { status: 204 }));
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

    await waitFor(() => {
      expect(screen.getByText('ada@example.com')).toBeInTheDocument();
    });

    await user.click(screen.getByRole('button', { name: 'Remove' }));

    await waitFor(() => {
      expect(screen.getByText('Not shared with anyone yet.')).toBeInTheDocument();
    });

    expect(fetchSpy).toHaveBeenCalledWith(
      `/api/notebooks/${NOTEBOOK.id}/shares/revoke`,
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ recipient: 'ada@example.com' }),
      }),
    );
  });

  it('stops offering the issued code when the refreshed status reports it disabled', async () => {
    const off: AccessCodeStatus = { isEnabled: false, code: null, createdAtUtc: null, updatedAtUtc: null };
    let finish!: (status: AccessCodeStatus) => void;
    vi.spyOn(notebookApi, 'accessCodeStatus')
      .mockResolvedValueOnce(off)
      .mockImplementationOnce(() => new Promise((resolve) => { finish = resolve; }));
    vi.spyOn(notebookApi, 'issueAccessCode').mockResolvedValue({
      code: 'issued-code', issuedAtUtc: '2026-11-22T00:00:00Z',
    });
    const user = userEvent.setup();
    render(
      <QueryClientProvider client={createQueryClient()}>
        <NotebookPanel notebook={NOTEBOOK} mode="code" onClose={vi.fn()} onChanged={vi.fn()} />
      </QueryClientProvider>,
    );
    await user.click(await screen.findByRole('button', { name: 'Enable and generate code' }));
    await screen.findByText('issued-code');
    expect(screen.getByRole('button', { name: 'Copy' })).toBeEnabled();
    finish(off);
    await screen.findByText('Access code is off');
    expect(screen.queryByText('issued-code')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copy' })).not.toBeInTheDocument();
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
                  code: 'secret-code-123',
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
      expect(screen.getByText('secret-code-123')).toBeInTheDocument();
    });

    await user.click(screen.getByRole('button', { name: 'Disable' }));

    await waitFor(() => {
      expect(screen.getByText('Access code is off')).toBeInTheDocument();
    });
    expect(screen.queryByText('secret-code-123')).not.toBeInTheDocument();

    view.unmount();

    const cacheKey = ['notebooks', SESSION.user.id, NOTEBOOK.id, 'access-code'];
    await waitFor(() => {
      expect(queryClient.getQueryData(cacheKey)).toBeUndefined();
    });
  });
});
