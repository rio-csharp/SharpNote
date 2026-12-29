import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { EMOJI_CATEGORIES } from './emoji-catalog';
import { EmojiPicker } from './EmojiPicker';

describe('EmojiPicker', () => {
  beforeEach(() => {
    localStorage.clear();
    resetI18nStoreForTest();
  });

  it('contains no duplicate emojis across categories', () => {
    const seen = new Set<string>();
    for (const category of EMOJI_CATEGORIES) {
      for (const emoji of category.emojis) {
        expect(seen.has(emoji), `Duplicate emoji found: ${emoji}`).toBe(false);
        seen.add(emoji);
      }
    }
  });

  it('resets the emoji grid scroll position when switching categories', async () => {
    const user = userEvent.setup();
    const { container } = render(<EmojiPicker onSelect={vi.fn()} />);

    const grid = container.querySelector<HTMLElement>('.overflow-y-auto');
    expect(grid).not.toBeNull();
    grid!.scrollTop = 180;

    await user.click(screen.getByRole('button', { name: 'Symbols & status' }));
    expect(grid!.scrollTop).toBe(0);
  });

  it('records a picked emoji to the front of Frequently used', async () => {
    const onSelect = vi.fn();
    const user = userEvent.setup();
    render(<EmojiPicker onSelect={onSelect} />);

    await user.click(screen.getByRole('button', { name: 'Symbols & status' }));
    await user.click(screen.getByRole('button', { name: '❌' }));

    expect(onSelect).toHaveBeenCalledWith('❌');
    const picker = screen.getByRole('group', { name: 'Emoji picker' });
    const frequentSection = picker.firstElementChild as HTMLElement;
    const firstFrequentButton = within(frequentSection).getAllByRole('button')[0];
    expect(firstFrequentButton).toHaveAccessibleName('❌');
  });
});
