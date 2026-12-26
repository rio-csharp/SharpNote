import { act, fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { MobileDrawer } from './MobileDrawer';
import { useDismissibleMenu } from './use-dismissible-menu';

function DrawerHarness() {
  const [open, setOpen] = useState(false);

  return (
    <div>
      <button type="button" onClick={() => setOpen(true)}>
        Open drawer
      </button>
      {open && (
        <MobileDrawer
          side="left"
          label="Navigation drawer"
          closeAt="(min-width: 64rem)"
          onClose={() => setOpen(false)}
        >
          <button type="button">First item</button>
          <button type="button" onClick={() => setOpen(false)}>
            Close drawer
          </button>
        </MobileDrawer>
      )}
    </div>
  );
}

function SidebarMenus() {
  const [menuOpen, setMenuOpen] = useState(false);
  useDismissibleMenu(menuOpen, () => setMenuOpen(false), '[data-notebook-menu]');

  return (
    <>
      <div hidden data-notebook-menu />
      <MobileDrawer side="left" label="Sidebar" closeAt="(min-width: 64rem)" onClose={vi.fn()}>
        <div data-notebook-menu>
          <button type="button" onClick={() => setMenuOpen(true)}>
            Menu
          </button>
          {menuOpen && <div role="menu" />}
        </div>
      </MobileDrawer>
    </>
  );
}

describe('MobileDrawer', () => {
  let query: EventTarget & { matches: boolean };

  beforeEach(() => {
    query = Object.assign(new EventTarget(), { matches: false });
    vi.stubGlobal('matchMedia', (media: string) => {
      expect(media).toBe('(min-width: 64rem)');
      return query;
    });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('closes the modal and removes the listener when the desktop layout becomes active', async () => {
    const remove = vi.spyOn(query, 'removeEventListener');
    const user = userEvent.setup();
    render(<DrawerHarness />);
    const trigger = screen.getByRole('button', { name: 'Open drawer' });
    await user.click(trigger);
    const dialog = screen.getByRole('dialog');

    act(() => {
      query.matches = true;
      query.dispatchEvent(Object.assign(new Event('change'), { matches: true }));
    });

    expect(dialog).not.toHaveAttribute('open');
    expect(dialog).not.toBeInTheDocument();
    expect(remove).toHaveBeenCalledWith('change', expect.any(Function));
    expect(trigger).toHaveFocus();
  });

  it('does not open a modal when the desktop layout is already active', async () => {
    query.matches = true;
    const user = userEvent.setup();
    render(<DrawerHarness />);
    await user.click(screen.getByRole('button', { name: 'Open drawer' }));
    expect(screen.queryByRole('dialog', { hidden: true })).not.toBeInTheDocument();
  });

  it('handles Escape on the mobile menu trigger even with a hidden desktop menu', async () => {
    const user = userEvent.setup();
    render(<SidebarMenus />);
    const trigger = screen.getByRole('button', { name: 'Menu' });
    await user.click(trigger);
    expect(screen.getByRole('menu')).toBeInTheDocument();

    expect(fireEvent.keyDown(trigger, { key: 'Escape' })).toBe(false);
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(fireEvent.keyDown(trigger, { key: 'Escape' })).toBe(true);
  });

  it('moves focus inside on open, closes on cancel/Escape, and restores trigger focus', async () => {
    const user = userEvent.setup();
    render(<DrawerHarness />);

    const trigger = screen.getByRole('button', { name: 'Open drawer' });
    await user.click(trigger);

    const dialog = screen.getByRole('dialog', { name: 'Navigation drawer' });
    expect(dialog).toHaveAttribute('data-drawer', 'left');
    expect(screen.getByRole('button', { name: 'First item' })).toHaveFocus();

    fireEvent(dialog, new Event('cancel', { cancelable: true }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
  });
});
