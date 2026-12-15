import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as aiApiModule from '@core/ai/ai-api';
import { AiChatPanel } from './AiChatPanel';

describe('AiChatPanel', () => {
  beforeEach(() => {
    vi.spyOn(aiApiModule.aiApi, 'listSessions').mockResolvedValue([]);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('defaults to read mode, sends notebookId/pageId/mode, and handles auto-compaction into a new session', async () => {
    const user = userEvent.setup();
    const streamSpy = vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'session.ready', data: { sessionId: 's-1', title: 'Update' } };
      yield { type: 'session.compacting', data: { sessionId: 's-1' } };
      yield {
        type: 'session.compacted',
        data: {
          previousSessionId: 's-1',
          sessionId: 's-2',
          title: 'Update',
          message: {
            id: 'm-compact',
            sequence: 1,
            role: 'user',
            kind: 'compaction',
            content: 'Prior summary',
            pageId: null,
            toolNames: [],
            createdAtUtc: '2026-12-15T00:00:00Z',
          },
        },
      };
      yield { type: 'text.delta', data: { text: 'Done in new session.' } };
      yield { type: 'run.completed', data: { sessionId: 's-2', inputTokens: 120 } };
    });

    render(<AiChatPanel notebookId="nb-1" pageId="page-42" />);

    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());

    expect(screen.getByRole('radio', { name: 'Read' })).toHaveAttribute('aria-checked', 'true');
    await user.click(screen.getByRole('radio', { name: 'Write' }));

    await user.type(textarea, 'Update this page');
    await user.click(screen.getByRole('button', { name: 'Send' }));

    expect(await screen.findByText('Prior summary')).toBeInTheDocument();
    expect(await screen.findByText('Done in new session.')).toBeInTheDocument();
    expect(streamSpy).toHaveBeenCalledWith(
      expect.objectContaining({
        notebookId: 'nb-1',
        content: 'Update this page',
        pageId: 'page-42',
        mode: 'write',
      }),
    );
  });

  it('disables input when viewing a compacted archived session', async () => {
    const user = userEvent.setup();
    vi.spyOn(aiApiModule.aiApi, 'listSessions').mockResolvedValue([
      {
        id: 's-old',
        notebookId: 'nb-1',
        title: 'Old Session',
        isCompacted: true,
        compactedFromSessionId: null,
        lastInputTokens: 70000,
        createdAtUtc: '2026-12-15T00:00:00Z',
        updatedAtUtc: '2026-12-15T00:00:00Z',
      },
    ]);
    vi.spyOn(aiApiModule.aiApi, 'getSession').mockResolvedValue({
      id: 's-old',
      notebookId: 'nb-1',
      title: 'Old Session',
      isCompacted: true,
      compactedFromSessionId: null,
      lastInputTokens: 70000,
      createdAtUtc: '2026-12-15T00:00:00Z',
      updatedAtUtc: '2026-12-15T00:00:00Z',
      messages: [
        {
          id: 'm-1',
          sequence: 1,
          role: 'user',
          kind: 'message',
          content: 'Archived question',
          pageId: null,
          toolNames: [],
          createdAtUtc: '2026-12-15T00:00:00Z',
        },
      ],
    });

    render(<AiChatPanel notebookId="nb-1" />);

    await waitFor(() =>
      expect(screen.getByRole('option', { name: 'Old Session (Compacted)' })).toBeInTheDocument(),
    );
    await user.selectOptions(screen.getByLabelText('Select AI session'), 's-old');

    expect(await screen.findByText('Archived question')).toBeInTheDocument();
    expect(screen.getByLabelText('Ask SharpNote AI…')).toBeDisabled();
  });
});
