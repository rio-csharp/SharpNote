import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import * as auth from '@core/auth/auth-store';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { HeaderControls } from './HeaderControls';

function renderHeaderControls() {
  vi.spyOn(auth, 'useAuth').mockReturnValue({
    user: {
      id: 'u1',
      userName: 'rio',
      displayName: 'Rio',
      email: 'rio@example.com',
      createdAtUtc: '',
    },
    sessionId: 'session-1',
    isAuthenticated: true,
    status: 'authenticated',
    error: null,
  });

  return render(
    <MemoryRouter>
      <HeaderControls />
    </MemoryRouter>,
  );
}

describe('HeaderControls keyboard accessibility', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    resetI18nStoreForTest();
  });

  it.each([
    ['ArrowDown', 'Profile & storage'],
    ['ArrowUp', 'Sign out'],
  ])('handles %s on the trigger after a click opens the menu', async (key, item) => {
    const user = userEvent.setup();
    renderHeaderControls();

    await user.click(screen.getByRole('button', { name: 'Rio' }));
    await user.keyboard(`{${key}}`);
    expect(screen.getByRole('menuitem', { name: item })).toHaveFocus();
  });

  it('opens with ArrowDown focusing the first item, supports ArrowUp, and restores trigger focus on Escape', async () => {
    const user = userEvent.setup();
    renderHeaderControls();

    const trigger = screen.getByRole('button', { name: 'Rio' });
    trigger.focus();

    await user.keyboard('{ArrowDown}');
    expect(screen.getByRole('menu')).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Profile & storage' })).toHaveFocus();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();

    await user.keyboard('{ArrowUp}');
    expect(screen.getByRole('menuitem', { name: 'Sign out' })).toHaveFocus();
  });
});
