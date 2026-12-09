import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { sessionRefresher } from '@core/auth/session-refresher';
import { tokenStorage } from '@core/auth/token-storage';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { createQueryClient } from '@core/query/query-client';
import { Register } from './Register';

function jsonResponse(data: unknown, status = 200): Response {
  const text = data === null || data === undefined ? '' : JSON.stringify(data);
  return new Response(text, {
    status,
    headers: text ? { 'Content-Type': 'application/json' } : undefined,
  });
}

function renderRegister() {
  const queryClient = createQueryClient();
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/register']}>
        <Routes>
          <Route path="/register" element={<Register />} />
          <Route path="/" element={<div />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('Register', () => {
  beforeEach(() => {
    localStorage.clear();
    tokenStorage.resetForTest();
    sessionRefresher.resetForTest();
    resetI18nStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('shows the field error on the label line instead of under the input', async () => {
    const user = userEvent.setup();
    renderRegister();

    await user.click(screen.getByRole('button', { name: 'Create account' }));

    const error = document.querySelector('#email-error');
    expect(error).not.toBeNull();
    expect(error?.textContent).toContain('Enter your email');
    expect(error?.parentElement?.querySelector('label')?.getAttribute('for')).toBe('email');
    expect(error?.closest('div.flex-col')?.querySelector('input')).not.toBeNull();
  });

  it('translates the conflict code the api answers with', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      jsonResponse(
        { code: 'email_already_registered', detail: 'This email address is already registered.' },
        409,
      ),
    );
    const user = userEvent.setup();
    renderRegister();

    await user.type(screen.getByLabelText('Email'), 'rio@example.com');
    await user.type(screen.getByLabelText('Username'), 'rio');
    await user.type(screen.getByLabelText('Display name'), 'Rio');
    await user.type(screen.getByLabelText('Password'), 'secret123');
    await user.click(screen.getByRole('button', { name: 'Create account' }));

    await waitFor(() => {
      expect(screen.getByRole('alert')).toHaveTextContent('That email is already registered.');
    });
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('validates username format and password max length before calling the api', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch');
    const user = userEvent.setup();
    renderRegister();

    await user.type(screen.getByLabelText('Email'), 'rio@example.com');
    await user.type(screen.getByLabelText('Username'), 'ab');
    await user.type(screen.getByLabelText('Display name'), 'Rio');
    await user.type(screen.getByLabelText('Password'), 'a'.repeat(129));
    await user.click(screen.getByRole('button', { name: 'Create account' }));

    expect(screen.getByText('Username must be at least 3 characters')).toBeInTheDocument();
    expect(screen.getByText('Password must be at most 128 characters')).toBeInTheDocument();
    expect(fetchSpy).not.toHaveBeenCalled();

    await user.clear(screen.getByLabelText('Username'));
    await user.type(screen.getByLabelText('Username'), 'bad-name');
    expect(
      screen.getByText('Username may only contain letters, digits and underscores'),
    ).toBeInTheDocument();
  });
});
