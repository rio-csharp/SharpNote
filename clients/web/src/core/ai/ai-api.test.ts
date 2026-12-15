import { afterEach, describe, expect, it, vi } from 'vitest';
import { httpClient } from '@core/http/http-client';
import { streamAiChat } from './ai-api';

function sseResponse(chunks: string[]): Response {
  const encoder = new TextEncoder();
  const stream = new ReadableStream<Uint8Array>({
    start(controller) {
      for (const chunk of chunks) {
        controller.enqueue(encoder.encode(chunk));
      }
      controller.close();
    },
  });
  return new Response(stream, {
    status: 200,
    headers: { 'Content-Type': 'text/event-stream' },
  });
}

describe('streamAiChat', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('sends pageId and mode and flushes trailing SSE event without ending blank line', async () => {
    const postStream = vi
      .spyOn(httpClient, 'postStream')
      .mockResolvedValue(
        sseResponse([
          'event: text.delta\ndata: {"text":"Hello"}\n\n',
          'event: run.completed\ndata: null',
        ]),
      );

    const events = [];
    for await (const event of streamAiChat([{ role: 'user', content: 'Hi' }], {
      pageId: 'page-123',
      mode: 'write',
    })) {
      events.push(event);
    }

    expect(postStream).toHaveBeenCalledWith(
      '/api/ai/chat/stream',
      { messages: [{ role: 'user', content: 'Hi' }], pageId: 'page-123', mode: 'write' },
      { signal: undefined },
    );
    expect(events).toEqual([
      { type: 'text.delta', data: { text: 'Hello' } },
      { type: 'run.completed', data: null },
    ]);
  });
});
