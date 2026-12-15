import type {
  CreateNotebookRequest as ApiCreateNotebookRequest,
  NotebookAccessCodeResponse,
  NotebookAccessCodeStatusResponse,
  NotebookInvitationResponse,
  NotebookReadResponse,
  NotebookResponse,
  NotebookShareResponse,
  NotebookSummaryResponse,
  PagedResponseOfNotebookSummaryResponse,
  UpdateNotebookRequest as ApiUpdateNotebookRequest,
} from '../api';
import { httpClient } from '../http/http-client';

const BASE_URL = '/api/notebooks';
export const NOTEBOOK_ACCESS_CODE_HEADER = 'X-Notebook-Code';

export function notebookCodeHeaders(code?: string | null): Record<string, string> | undefined {
  return code ? { [NOTEBOOK_ACCESS_CODE_HEADER]: code } : undefined;
}

export type NotebookVisibility = 'private' | 'public';
export type NotebookRole = 'read' | 'write' | 'manage';
export type NotebookAccessKind = 'public' | 'owner' | 'shared' | 'access-code';

export type NotebookSummary = Omit<NotebookSummaryResponse, 'visibility' | 'role'> & {
  visibility: NotebookVisibility;
  role: NotebookRole | null;
};

export type Notebook = Omit<NotebookResponse, 'visibility'> & {
  visibility: NotebookVisibility;
};

export type NotebookRead = Omit<NotebookReadResponse, 'visibility' | 'access' | 'role'> & {
  visibility: NotebookVisibility;
  access: NotebookAccessKind;
  role: NotebookRole | null;
};

export type NotebookShare = Omit<NotebookShareResponse, 'role'> & {
  role: NotebookRole;
};

export type NotebookInvitation = Omit<NotebookInvitationResponse, 'role'> & {
  role: NotebookRole;
};

export type AccessCodeStatus = NotebookAccessCodeStatusResponse;
export type AccessCodeIssued = NotebookAccessCodeResponse;

export type NotebookPage = Omit<
  PagedResponseOfNotebookSummaryResponse,
  'items' | 'totalPages'
> & {
  items: NotebookSummary[];
  totalPages: number;
};

export type CreateNotebookRequest = Omit<ApiCreateNotebookRequest, 'visibility'> & {
  visibility: NotebookVisibility;
};

export type UpdateNotebookRequest = ApiUpdateNotebookRequest;

export type NotebookScope = 'public' | 'shared' | 'mine' | 'trash';

export interface ListOptions {
  search: string;
  page: number;
  pageSize: number;
}

const SCOPE_PATHS: Readonly<Record<NotebookScope, string>> = {
  public: `${BASE_URL}/public`,
  shared: `${BASE_URL}/shared`,
  mine: BASE_URL,
  trash: `${BASE_URL}/trash`,
};

export const notebookApi = {
  list(scope: NotebookScope, options: ListOptions, signal?: AbortSignal): Promise<NotebookPage> {
    return httpClient.get<NotebookPage>(SCOPE_PATHS[scope], {
      params: {
        page: options.page,
        pageSize: options.pageSize,
        search: options.search || undefined,
      },
      auth: scope === 'public' ? 'none' : 'required',
      signal,
    });
  },

  listInvitations(signal?: AbortSignal): Promise<NotebookInvitation[]> {
    return httpClient.get<NotebookInvitation[]>(`${BASE_URL}/shared/invitations`, { signal });
  },

  acceptInvitation(notebookId: string, invitationId: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/${notebookId}/invitations/${invitationId}/accept`);
  },

  declineInvitation(notebookId: string, invitationId: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/${notebookId}/invitations/${invitationId}/decline`);
  },

  leaveShared(notebookId: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/${notebookId}/shares/leave`);
  },

  get(id: string, signal?: AbortSignal): Promise<Notebook> {
    return httpClient.get<Notebook>(`${BASE_URL}/${id}`, { signal });
  },

  getByUrl(
    userName: string,
    slug: string,
    code?: string | null,
    signal?: AbortSignal,
  ): Promise<NotebookRead> {
    return httpClient.get<NotebookRead>(
      `${BASE_URL}/by-url/${encodeURIComponent(userName)}/${encodeURIComponent(slug)}`,
      {
        headers: notebookCodeHeaders(code),
        auth: 'optional',
        signal,
      },
    );
  },

  verifyAccessCode(userName: string, slug: string, code: string): Promise<void> {
    return httpClient.post<void>(
      `${BASE_URL}/by-url/${encodeURIComponent(userName)}/${encodeURIComponent(slug)}/access-code`,
      { code },
      { auth: 'none' },
    );
  },

  create(body: CreateNotebookRequest): Promise<Notebook> {
    return httpClient.post<Notebook>(BASE_URL, body);
  },

  update(id: string, body: UpdateNotebookRequest): Promise<Notebook> {
    return httpClient.put<Notebook>(`${BASE_URL}/${id}`, body);
  },

  changeVisibility(id: string, visibility: NotebookVisibility): Promise<Notebook> {
    return httpClient.put<Notebook>(`${BASE_URL}/${id}/visibility`, { visibility });
  },

  trash(id: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/${id}/trash`);
  },

  restore(id: string): Promise<Notebook> {
    return httpClient.post<Notebook>(`${BASE_URL}/${id}/restore`);
  },

  delete(id: string): Promise<void> {
    return httpClient.delete<void>(`${BASE_URL}/${id}`);
  },

  rename(id: string, slug: string): Promise<Notebook> {
    return httpClient.put<Notebook>(`${BASE_URL}/${id}/slug`, { slug });
  },

  listShares(id: string, signal?: AbortSignal): Promise<NotebookShare[]> {
    return httpClient.get<NotebookShare[]>(`${BASE_URL}/${id}/shares`, { signal });
  },

  share(id: string, recipient: string, role: NotebookRole): Promise<NotebookShare> {
    return httpClient.post<NotebookShare>(`${BASE_URL}/${id}/shares`, { recipient, role });
  },

  revokeShare(id: string, recipient: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/${id}/shares/revoke`, { recipient });
  },

  accessCodeStatus(id: string, signal?: AbortSignal): Promise<AccessCodeStatus> {
    return httpClient.get<AccessCodeStatus>(`${BASE_URL}/${id}/access-code`, { signal });
  },

  issueAccessCode(id: string): Promise<AccessCodeIssued> {
    return httpClient.post<AccessCodeIssued>(`${BASE_URL}/${id}/access-code`);
  },

  disableAccessCode(id: string): Promise<void> {
    return httpClient.delete<void>(`${BASE_URL}/${id}/access-code`);
  },
};
