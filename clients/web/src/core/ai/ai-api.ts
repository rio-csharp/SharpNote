import type { AiChatRequest, AiInputMessage } from '@core/api';
import { httpClient } from '@core/http/http-client';

export type AiChatMessage = AiInputMessage;

export type AiMode = 'read' | 'write' | 'manage';

export type AiStreamEvent =
  | { type: 'text.delta'; data: { text: string } }
  | { type: 'tool.started'; data: { id: string; name: string; arguments?: string } }
  | { type: 'tool.finished'; data: { id: string; name: string; isError?: boolean } }
  | { type: 'run.completed'; data: null }
  | { type: 'run.failed'; data: { message: string } };

export interface StreamAiChatOptions {
  pageId?: string | null;
  mode?: AiMode;
  signal?: AbortSignal;
}

function asRecord(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : null;
}

function readString(record: Record<string, unknown> | null, key: string): string {
  const value = record?.[key];
  return typeof value === 'string' ? value : '';
}

function parseSseEvent(raw: string): AiStreamEvent | null {
  const normalized = raw.replace(/\r\n/g, '\n').trim();
  if (!normalized) return null;

  let type: string | null = null;
  const dataLines: string[] = [];
  for (const line of normalized.split('\n')) {
    if (line.startsWith('event:')) {
      type = line.slice(6).trim();
    } else if (line.startsWith('data:')) {
      dataLines.push(line.slice(5).trimStart());
    }
  }

  if (!type || dataLines.length === 0) return null;
  const parsed: unknown = JSON.parse(dataLines.join('\n'));
  const record = asRecord(parsed);

  switch (type) {
    case 'text.delta':
      return { type, data: { text: readString(record, 'text') } };
    case 'tool.started':
      return {
        type,
        data: {
          id: readString(record, 'id'),
          name: readString(record, 'name'),
          ...(record && 'arguments' in record ? { arguments: readString(record, 'arguments') } : {}),
        },
      };
    case 'tool.finished':
      return {
        type,
        data: {
          id: readString(record, 'id'),
          name: readString(record, 'name'),
          ...(record && 'isError' in record ? { isError: Boolean(record['isError']) } : {}),
        },
      };
    case 'run.completed':
      return { type, data: null };
    case 'run.failed':
      return { type, data: { message: readString(record, 'message') } };
    default:
      return null;
  }
}

export async function* streamAiChat(
  messages: readonly AiChatMessage[],
  options: StreamAiChatOptions = {},
): AsyncGenerator<AiStreamEvent> {
  const { pageId = null, mode = 'read', signal } = options;
  const body: AiChatRequest = {
    messages: [...messages],
    pageId,
    mode,
  };
  const response = await httpClient.postStream('/api/ai/chat/stream', body, { signal });
  if (!response.body) {
    throw new Error('AI response body is empty.');
  }

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';
  let completed = false;
  try {
    while (true) {
      const result = await reader.read();
      buffer += decoder.decode(result.value ?? new Uint8Array(), { stream: !result.done });
      const events = buffer.split(/\r?\n\r?\n/);
      buffer = events.pop() ?? '';
      for (const raw of events) {
        const parsed = parseSseEvent(raw);
        if (parsed) yield parsed;
      }
      if (result.done) {
        const trailing = parseSseEvent(buffer);
        if (trailing) yield trailing;
        completed = true;
        break;
      }
    }
  } finally {
    if (!completed) {
      await reader.cancel().catch(() => undefined);
    }
    reader.releaseLock();
  }
}
