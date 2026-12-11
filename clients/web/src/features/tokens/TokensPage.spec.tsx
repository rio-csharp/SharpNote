import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { PersonalAccessTokenResponse } from '@core/api';
import { TokensPage } from './TokensPage';

const { listMock, createMock, revokeMock, listGrantsMock, revokeGrantMock } = vi.hoisted(() => ({
  listMock: vi.fn(),
  createMock: vi.fn(),
  revokeMock: vi.fn(),
  listGrantsMock: vi.fn(),
  revokeGrantMock: vi.fn(),
}));

vi.mock('@core/tokens/token-api', () => ({
  tokenApi: {
    list: listMock,
    create: createMock,
    revoke: revokeMock,
  },
}));

vi.mock('@core/oauth/oauth-api', () => ({
  oauthApi: {
    listGrants: listGrantsMock,
    revokeGrant: revokeGrantMock,
  },
}));

function renderTokensPage() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('TokensPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    listGrantsMock.mockResolvedValue([]);
  });

  it.each(['write', 'manage'] as const)(
    'creates a %s token, shows plaintext once, and revokes a token',
    async (scope) => {
      const existing: PersonalAccessTokenResponse = {
        id: 'tok-1',
        name: 'Cursor',
        tokenPrefix: 'sn_pat_11111111',
        scope: 'read',
        createdAtUtc: '2026-12-01T00:00:00Z',
        expiresAtUtc: null,
        lastUsedAtUtc: null,
        revokedAtUtc: null,
      };

      listMock.mockResolvedValue([existing]);
      createMock.mockResolvedValue({
        token: {
          id: 'tok-2',
          name: 'Claude Code',
          tokenPrefix: 'sn_pat_22222222',
          scope,
          createdAtUtc: '2026-12-10T00:00:00Z',
          expiresAtUtc: null,
          lastUsedAtUtc: null,
          revokedAtUtc: null,
        },
        plaintextToken: 'sn_pat_22222222_full_secret_value',
      });
      revokeMock.mockResolvedValue(undefined);

      renderTokensPage();

      expect(await screen.findByText('Cursor')).toBeInTheDocument();
      expect(screen.getByText('sn_pat_11111111…')).toBeInTheDocument();

      fireEvent.click(screen.getByRole('button', { name: 'New token' }));
      const permissions = screen.getByLabelText('Permissions');
      expect(permissions).toHaveValue('write');
      if (scope === 'manage') {
        fireEvent.change(permissions, { target: { value: 'manage' } });
      }
      fireEvent.change(screen.getByLabelText('Token name'), { target: { value: 'Claude Code' } });
      fireEvent.click(screen.getByRole('button', { name: 'Create token' }));

      expect(await screen.findByText('sn_pat_22222222_full_secret_value')).toBeInTheDocument();
      expect(createMock).toHaveBeenCalledWith(
        expect.objectContaining({ name: 'Claude Code', scope }),
      );

      fireEvent.click(screen.getByRole('button', { name: 'Revoke' }));
      const confirmButtons = screen.getAllByRole('button', { name: 'Revoke' });
      const confirmButton = confirmButtons.at(-1);
      expect(confirmButton).toBeDefined();
      fireEvent.click(confirmButton!);

      await waitFor(() => {
        expect(revokeMock).toHaveBeenCalledWith('tok-1');
      });
    },
  );
});
