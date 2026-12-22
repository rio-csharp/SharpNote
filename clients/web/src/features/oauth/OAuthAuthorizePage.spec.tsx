import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { OAuthAuthorizePage } from './OAuthAuthorizePage';

const { getContextMock, approveMock } = vi.hoisted(() => ({
  getContextMock: vi.fn(),
  approveMock: vi.fn(),
}));

vi.mock('@core/oauth/oauth-api', () => ({
  oauthApi: {
    getContext: getContextMock,
    approve: approveMock,
  },
}));

function renderPage(initialEntry: string) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialEntry]}>
        <OAuthAuthorizePage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('OAuthAuthorizePage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('defaults to read, shows replacement warning when hasActiveGrant is true, and submits selected tier', async () => {
    getContextMock.mockResolvedValue({
      clientId: 'sn_client_1',
      clientName: 'Gemini MCP',
      redirectUri: 'https://vertexaisearch.cloud.google.com/oauth-redirect',
      scopes: ['mcp:read', 'mcp:write', 'mcp:manage'],
      resource: 'https://note.example.com/mcp',
      state: 'xyz',
      hasActiveGrant: true,
    });
    approveMock.mockResolvedValue({
      redirectUrl: 'https://vertexaisearch.cloud.google.com/oauth-redirect?code=abc&state=xyz',
    });

    const assignSpy = vi.fn();
    Object.defineProperty(window, 'location', {
      value: { assign: assignSpy },
      writable: true,
    });

    renderPage(
      '/connect/authorize?client_id=sn_client_1&redirect_uri=https%3A%2F%2Fvertexaisearch.cloud.google.com%2Foauth-redirect&response_type=code&scope=mcp%3Aread+mcp%3Awrite+mcp%3Amanage&code_challenge=challenge&code_challenge_method=S256&state=xyz',
    );

    expect(await screen.findByText(/Gemini MCP/)).toBeInTheDocument();
    expect(screen.getByText(/https:\/\/note\.example\.com\/mcp/)).toBeInTheDocument();
    expect(screen.getByRole('note')).toHaveTextContent(/replace your existing active grant/i);
    expect(screen.getByRole('radio', { name: 'Read only' })).toBeChecked();

    fireEvent.click(screen.getByRole('radio', { name: 'Manage' }));
    fireEvent.click(screen.getByRole('button', { name: 'Allow' }));

    await waitFor(() => {
      expect(approveMock).toHaveBeenCalledWith(
        expect.objectContaining({
          clientId: 'sn_client_1',
          approve: true,
          scope: 'mcp:read mcp:write mcp:manage',
          approvedScope: 'mcp:manage',
        }),
      );
    });
    expect(assignSpy).toHaveBeenCalledWith(
      'https://vertexaisearch.cloud.google.com/oauth-redirect?code=abc&state=xyz',
    );
  });

  it('only offers read when the client explicitly requests read and omits replacement warning when no active grant', async () => {
    getContextMock.mockResolvedValue({
      clientId: 'sn_client_1',
      clientName: 'Read-only MCP',
      redirectUri: 'http://127.0.0.1:49152/callback',
      scopes: ['mcp:read'],
      resource: 'https://note.example.com/mcp',
      state: null,
      hasActiveGrant: false,
    });
    approveMock.mockResolvedValue({ redirectUrl: 'http://127.0.0.1:49152/callback?code=abc' });

    renderPage('/connect/authorize?client_id=sn_client_1&scope=mcp%3Aread');

    expect(await screen.findByRole('radio', { name: 'Read only' })).toBeChecked();
    expect(screen.queryByRole('note')).not.toBeInTheDocument();
    expect(screen.getAllByRole('radio')).toHaveLength(1);
    fireEvent.click(screen.getByRole('button', { name: 'Deny' }));

    await waitFor(() => {
      expect(approveMock).toHaveBeenCalledWith(
        expect.objectContaining({ approve: false, approvedScope: null }),
      );
    });
  });
});
