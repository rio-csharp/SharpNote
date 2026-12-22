import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { PersonalAccessTokenResponse } from '@core/api';
import { useAuthStore } from '@core/auth/auth-store';
import { PersonalAccessTokens } from './PersonalAccessTokens';

const { listMock, createMock, revokeMock } = vi.hoisted(() => ({
  listMock: vi.fn(),
  createMock: vi.fn(),
  revokeMock: vi.fn(),
}));

vi.mock('@core/tokens/token-api', () => ({
  tokenApi: {
    list: listMock,
    create: createMock,
    revoke: revokeMock,
  },
}));

function renderSection() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  render(
    <QueryClientProvider client={queryClient}>
      <PersonalAccessTokens />
    </QueryClientProvider>,
  );
  return queryClient;
}

describe('PersonalAccessTokens', () => {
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

  it('blocks dismissal while creating and never returns the plaintext to the mutation cache', async () => {
    listMock.mockResolvedValue([]);
    let finish!: (result: { plaintextToken: string }) => void;
    createMock.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finish = resolve;
        }),
    );
    const client = renderSection();
    fireEvent.click(await screen.findByRole('button', { name: 'New token' }));
    fireEvent.change(screen.getByLabelText('Token name'), { target: { value: 'Pi' } });
    fireEvent.click(screen.getByRole('button', { name: 'Create token' }));
    await waitFor(() => expect(createMock).toHaveBeenCalledOnce());
    const dialog = screen.getByRole('dialog');
    expect(dialog).toHaveAttribute('closedby', 'none');
    expect(screen.getByRole('button', { name: 'Close' })).toBeDisabled();
    fireEvent(dialog, new Event('cancel', { cancelable: true }));
    expect(dialog).toBeInTheDocument();
    finish({ plaintextToken: 'one-time-value' });
    expect(await screen.findByText('one-time-value')).toBeInTheDocument();
    await waitFor(() => expect(dialog).toHaveAttribute('closedby', 'any'));
    fireEvent.click(screen.getAllByRole('button', { name: 'Close' })[0]!);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(
      client
        .getMutationCache()
        .getAll()
        .every((m) => m.state.data === undefined),
    ).toBe(true);
  });

  it('defaults form to read and 90d, supports never expiry, reveals once, and revokes', async () => {
    const existing: PersonalAccessTokenResponse = {
      id: 'tok-1',
      name: 'Cursor',
      tokenPrefix: 'sn_pat_11111111',
      scope: 'read',
      createdAtUtc: '2026-12-01T00:00:00Z',
      expiresAtUtc: null,
      lastUsedAtUtc: null,
    };

    listMock.mockResolvedValue([existing]);
    createMock.mockResolvedValue({
      token: {
        id: 'tok-2',
        name: 'Pi',
        tokenPrefix: 'sn_pat_22222222',
        scope: 'read',
        createdAtUtc: '2026-12-10T00:00:00Z',
        expiresAtUtc: null,
        lastUsedAtUtc: null,
      },
      plaintextToken: 'sn_pat_22222222_full_secret_value',
    });
    revokeMock.mockResolvedValue(undefined);

    renderSection();

    expect(await screen.findByText('Cursor')).toBeInTheDocument();
    expect(screen.getByText('sn_pat_11111111…')).toBeInTheDocument();
    expect(screen.getByText('No expiration')).toBeInTheDocument();
    expect(screen.getByText('Never used')).toBeInTheDocument();
    expect(screen.queryByText('Expired')).not.toBeInTheDocument();
    expect(screen.queryByText('Revoked')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'New token' }));
    expect(screen.getByLabelText('Permissions')).toHaveValue('read');
    expect(screen.getByLabelText('Expiration')).toHaveValue('90d');

    fireEvent.change(screen.getByLabelText('Token name'), { target: { value: 'Pi' } });
    fireEvent.change(screen.getByLabelText('Expiration'), { target: { value: 'never' } });
    fireEvent.click(screen.getByRole('button', { name: 'Create token' }));

    expect(await screen.findByText('sn_pat_22222222_full_secret_value')).toBeInTheDocument();
    expect(createMock).toHaveBeenCalledWith({
      name: 'Pi',
      scope: 'read',
      expiresAtUtc: null,
    });

    fireEvent.click(screen.getAllByRole('button', { name: 'Close' }).at(-1)!);
    expect(screen.queryByText('sn_pat_22222222_full_secret_value')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Revoke' }));
    fireEvent.click(screen.getAllByRole('button', { name: 'Revoke' }).at(-1)!);
    await waitFor(() => {
      expect(revokeMock).toHaveBeenCalledWith('tok-1');
    });
  });
});
