import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { OAuthGrantResponse } from '@core/api';
import { useAuthStore } from '@core/auth/auth-store';
import { ConnectedApps } from './ConnectedApps';

const { listGrantsMock, revokeGrantMock } = vi.hoisted(() => ({
  listGrantsMock: vi.fn(),
  revokeGrantMock: vi.fn(),
}));

vi.mock('@core/oauth/oauth-api', () => ({
  oauthApi: {
    listGrants: listGrantsMock,
    revokeGrant: revokeGrantMock,
  },
}));

function renderSection() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <ConnectedApps />
    </QueryClientProvider>,
  );
}

describe('ConnectedApps', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    useAuthStore.setState({
      status: 'authenticated',
      user: {
        id: 'user-1',
        userName: 'rio',
        email: 'rio@example.com',
        displayName: 'Rio',
        createdAtUtc: '2026-12-01T00:00:00Z',
      },
      sessionId: 'session-1',
      error: null,
    });
  });

  it('distinguishes same-name connected apps by clientId and only allows revoke', async () => {
    const grants: OAuthGrantResponse[] = [
      {
        sessionId: 'sess-1',
        clientId: 'sn_client_aaa',
        clientName: 'Gemini MCP',
        scopes: ['mcp:read'],
        resource: 'https://api.example.com/mcp',
        createdAtUtc: '2026-12-01T00:00:00Z',
        expiresAtUtc: '2027-01-01T00:00:00Z',
      },
      {
        sessionId: 'sess-2',
        clientId: 'sn_client_bbb',
        clientName: 'Gemini MCP',
        scopes: ['mcp:read', 'mcp:write'],
        resource: 'https://api.example.com/mcp',
        createdAtUtc: '2026-12-02T00:00:00Z',
        expiresAtUtc: '2027-01-02T00:00:00Z',
      },
    ];
    listGrantsMock.mockResolvedValue(grants);
    revokeGrantMock.mockResolvedValue(undefined);

    renderSection();

    expect(await screen.findByText('sn_client_aaa')).toBeInTheDocument();
    expect(screen.getByText('sn_client_bbb')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Delete' })).not.toBeInTheDocument();
    expect(screen.getByText(/15-minute lifetime/)).toBeInTheDocument();

    fireEvent.click(screen.getAllByRole('button', { name: 'Revoke' })[0]!);
    fireEvent.click(screen.getAllByRole('button', { name: 'Revoke' }).at(-1)!);
    await waitFor(() => expect(revokeGrantMock).toHaveBeenCalledWith('sess-1'));
  });
});
