import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { aiApi, type AiSessionSummaryResponse } from '@core/ai/ai-api';
import * as aiApiModule from '@core/ai/ai-api';
import { HttpError } from '@core/http/http-error';
import { useAiChat } from './use-ai-chat';

vi.mock('./AiMarkdown', () => ({ AiMarkdown: () => null }));

const session: AiSessionSummaryResponse = {
  id: 's1',
  notebookId: 'nb1',
  title: 'Chat',
  createdAtUtc: '2026-12-01T00:00:00Z',
  updatedAtUtc: '2026-12-01T00:00:00Z',
  isCompacted: false,
  compactedFromSessionId: null,
  lastInputTokens: 0,
};
const updated = { ...session, updatedAtUtc: '2026-12-01T00:01:00Z' };
const reply = {
  id: 'm1',
  sequence: 1,
  role: 'assistant',
  kind: 'message',
  content: 'Remote reply',
  reasoningContent: null,
  pageId: null,
  toolNames: [],
  createdAtUtc: updated.updatedAtUtc,
};

const list = vi.fn<typeof aiApi.listSessions>();
const detail = vi.fn<typeof aiApi.getSession>();

beforeEach(() => {
  vi.useFakeTimers();
  vi.spyOn(aiApi, 'listSessions').mockImplementation(list.mockReset().mockResolvedValue([session]));
  vi.spyOn(aiApi, 'getSession').mockImplementation(
    detail.mockReset().mockResolvedValue({ ...session, messages: [] }),
  );
});

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

async function advance(ms: number) {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(ms);
  });
}

async function openChat() {
  const chat = renderHook((active) => useAiChat({ notebookId: 'nb1', active }), {
    initialProps: true,
  });
  await advance(0);
  expect(chat.result.current.loadingSessions).toBe(false);
  return chat;
}

it('only reloads changed history and leaves unsent text untouched', async () => {
  const { result } = await openChat();
  act(() => result.current.setInput('Unsent draft'));
  await advance(5_000);
  expect(list).toHaveBeenCalledTimes(2);
  expect(detail).toHaveBeenCalledOnce();
  list.mockResolvedValue([updated]);
  detail.mockResolvedValue({ ...updated, messages: [reply] });
  await advance(5_000);
  expect(result.current.messages[0]?.content).toBe('Remote reply');
  expect(result.current.input).toBe('Unsent draft');
  await advance(5_000);
  expect(detail).toHaveBeenCalledTimes(2);
});

it('keeps the original delete target while another device compacts the session', async () => {
  const { result } = await openChat();
  const remove = vi.spyOn(aiApi, 'deleteSession').mockResolvedValue(undefined);
  const continuation = { ...updated, id: 's2', compactedFromSessionId: session.id };
  act(() => result.current.openDeleteConfirm());
  list.mockResolvedValue([continuation, { ...updated, isCompacted: true }]);
  detail.mockResolvedValue({ ...continuation, messages: [reply] });
  await advance(10_000);
  expect(list).toHaveBeenCalledOnce();
  expect(result.current.activeSessionId).toBe(session.id);
  await act(() => result.current.handleSelectSession(continuation.id));
  expect(result.current.deleteTarget?.id).toBe(session.id);
  list.mockResolvedValue([continuation]);
  await act(() => result.current.confirmDeleteSession());
  expect(remove).toHaveBeenCalledWith(session.id);
  expect(result.current.activeSessionId).toBe(continuation.id);
});

it('clears a remotely deleted session only after checking its detail, keeping the draft', async () => {
  detail.mockResolvedValueOnce({ ...session, messages: [reply] });
  const { result } = await openChat();
  act(() => result.current.setInput('Keep my draft'));
  list.mockResolvedValue([]);
  detail
    .mockRejectedValueOnce(new Error('network'))
    .mockRejectedValueOnce(
      new HttpError(404, 'Not found', '/api/ai/sessions/s1', { code: 'ai_session_not_found' }),
    );
  await advance(5_000);
  expect(result.current.activeSessionId).toBe(session.id);
  await advance(10_000);
  expect(result.current.activeSessionId).toBeNull();
  expect(result.current.messages).toEqual([]);
  expect(result.current.sessions).toEqual([]);
  expect(result.current.input).toBe('Keep my draft');
});

it('retains an active session outside the latest 50 without downloading it every poll', async () => {
  const { result } = await openChat();
  list.mockResolvedValue(
    Array.from({ length: 50 }, (_, index) => ({ ...updated, id: `other-${index}` })),
  );
  await advance(5_000);
  expect(result.current.activeSessionId).toBe(session.id);
  expect(result.current.sessions).toContainEqual(session);
  list.mockResolvedValue(
    Array.from({ length: 50 }, (_, index) => ({ ...updated, id: `new-${index}` })),
  );
  await advance(10_000);
  expect(detail).toHaveBeenCalledTimes(2);
  detail.mockRejectedValueOnce(
    new HttpError(404, 'Not found', '/api/ai/sessions/s1', { code: 'ai_session_not_found' }),
  );
  await advance(50_000);
  expect(result.current.activeSessionId).toBeNull();
});

it('restores a send rejected before the next poll after remote deletion', async () => {
  const { result } = await openChat();
  vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(() => {
    throw new HttpError(404, 'Not found', '/api/ai/chat/stream', { code: 'ai_session_not_found' });
  });
  act(() => result.current.setInput('Keep this'));
  await act(() => result.current.sendMessage());
  expect(result.current.input).toBe('Keep this');
  expect(result.current.activeSessionId).toBeNull();
  expect(result.current.messages).toEqual([]);
  expect(result.current.sessions).toEqual([]);
});

it('reconciles remote history even when run completion already refreshed the summary', async () => {
  const { result } = await openChat();
  vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
    await Promise.resolve();
    yield { type: 'session.ready', data: { sessionId: session.id, title: session.title } };
    yield { type: 'run.completed', data: { sessionId: session.id } };
  });
  list.mockResolvedValue([updated]);
  detail.mockResolvedValue({
    ...updated,
    messages: [reply, { ...reply, id: 'm2', role: 'user', content: 'Local' }],
  });
  act(() => result.current.setInput('Local'));
  await act(() => result.current.sendMessage());
  expect(result.current.sessions[0]).toEqual(updated);
  await advance(5_000);
  expect(result.current.messages.map((message) => message.content)).toEqual([
    'Remote reply',
    'Local',
  ]);
  await advance(5_000);
  expect(detail).toHaveBeenCalledTimes(2);
});

it('follows remote compaction without losing the draft', async () => {
  const { result } = await openChat();
  const continuation = { ...updated, id: 's2', compactedFromSessionId: session.id };
  act(() => result.current.setInput('Draft'));
  list.mockResolvedValue([continuation, { ...updated, isCompacted: true }]);
  detail.mockResolvedValue({ ...continuation, messages: [reply] });
  await advance(5_000);
  expect(result.current.activeSessionId).toBe(continuation.id);
  expect(result.current.input).toBe('Draft');
});

it('discovers the first conversation created on another device and retries a failed history read', async () => {
  list.mockResolvedValueOnce([]);
  detail
    .mockRejectedValueOnce(new Error('offline'))
    .mockResolvedValue({ ...session, messages: [reply] });
  const { result } = await openChat();
  await advance(5_000);
  expect(result.current.activeSessionId).toBeNull();
  await advance(10_000);
  expect(result.current.activeSessionId).toBe(session.id);
  expect(result.current.messages[0]?.content).toBe('Remote reply');
});

it('stops when hidden and checks immediately when the tab or AI panel returns', async () => {
  const { rerender } = await openChat();
  const hidden = vi.spyOn(document, 'hidden', 'get').mockReturnValue(true);
  document.dispatchEvent(new Event('visibilitychange'));
  await advance(30_000);
  expect(list).toHaveBeenCalledOnce();
  hidden.mockReturnValue(false);
  document.dispatchEvent(new Event('visibilitychange'));
  await advance(0);
  expect(list).toHaveBeenCalledTimes(2);
  rerender(false);
  await advance(30_000);
  expect(list).toHaveBeenCalledTimes(2);
  rerender(true);
  await advance(0);
  expect(list).toHaveBeenCalledTimes(3);
});

it('backs off after errors and does not overlap requests or apply a late result to a new chat', async () => {
  const { result } = await openChat();
  list.mockRejectedValueOnce(new Error('offline'));
  await advance(10_000);
  expect(list).toHaveBeenCalledTimes(2);
  expect(result.current.error).toBeNull();
  let finish!: (sessions: AiSessionSummaryResponse[]) => void;
  list.mockReturnValueOnce(
    new Promise((resolve) => {
      finish = resolve;
    }),
  );
  await advance(60_000);
  expect(list).toHaveBeenCalledTimes(3);
  act(() => result.current.startNewSession());
  expect(list.mock.calls[2]?.[1]?.aborted).toBe(true);
  finish([updated]);
  await advance(0);
  expect(result.current.activeSessionId).toBeNull();
  expect(detail).toHaveBeenCalledOnce();
});
