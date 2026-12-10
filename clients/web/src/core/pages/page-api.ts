import { httpClient } from '../http/http-client';
import { NOTEBOOK_ACCESS_CODE_HEADER } from '../notebooks/notebook-api';

export type PageKind = 'document' | 'folder';

export interface PageDetail {
  id: string;
  notebookId: string;
  parentId: string | null;
  kind: PageKind;
  title: string;
  slug: string;
  sortKey: string;
  isArchived: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface PageTreeNode {
  id: string;
  parentId: string | null;
  kind: PageKind;
  title: string;
  slug: string;
  sortKey: string;
  isArchived: boolean;
  children: PageTreeNode[];
}

export interface TrashedPage {
  id: string;
  notebookId: string;
  parentId: string | null;
  kind: PageKind;
  title: string;
  slug: string;
  trashedAtUtc: string;
}

export interface TrashedPageList {
  items: TrashedPage[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface CreatePageRequest {
  title: string;
  parentId?: string | null;
  kind?: PageKind;
  slug?: string | null;
  afterPageId?: string | null;
}

export interface UpdatePageRequest {
  title: string;
  isArchived?: boolean;
}

export interface MovePageRequest {
  parentId: string | null;
  afterPageId: string | null;
}

function codeHeaders(code?: string | null): Record<string, string> | undefined {
  return code ? { [NOTEBOOK_ACCESS_CODE_HEADER]: code } : undefined;
}

export const pageApi = {
  tree(notebookId: string, code?: string | null, signal?: AbortSignal): Promise<PageTreeNode[]> {
    return httpClient.get<PageTreeNode[]>(`/api/notebooks/${notebookId}/tree`, {
      headers: codeHeaders(code),
      signal,
    });
  },

  get(id: string, code?: string | null, signal?: AbortSignal): Promise<PageDetail> {
    return httpClient.get<PageDetail>(`/api/pages/${id}`, {
      headers: codeHeaders(code),
      signal,
    });
  },

  getByUrl(
    userName: string,
    notebookSlug: string,
    pageSlug: string,
    code?: string | null,
    signal?: AbortSignal,
  ): Promise<PageDetail> {
    return httpClient.get<PageDetail>(
      `/api/notebooks/by-url/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}/pages/${encodeURIComponent(pageSlug)}`,
      {
        headers: codeHeaders(code),
        signal,
      },
    );
  },

  create(notebookId: string, body: CreatePageRequest): Promise<PageDetail> {
    return httpClient.post<PageDetail>(`/api/notebooks/${notebookId}/pages`, body);
  },

  update(id: string, body: UpdatePageRequest): Promise<PageDetail> {
    return httpClient.put<PageDetail>(`/api/pages/${id}`, body);
  },

  changeSlug(id: string, slug: string): Promise<PageDetail> {
    return httpClient.put<PageDetail>(`/api/pages/${id}/slug`, { slug });
  },

  move(id: string, body: MovePageRequest): Promise<PageDetail> {
    return httpClient.post<PageDetail>(`/api/pages/${id}/move`, body);
  },

  trash(id: string): Promise<void> {
    return httpClient.post<void>(`/api/pages/${id}/trash`);
  },

  listTrash(
    notebookId: string,
    page: number,
    pageSize: number,
    signal?: AbortSignal,
  ): Promise<TrashedPageList> {
    return httpClient.get<TrashedPageList>(`/api/notebooks/${notebookId}/pages/trash`, {
      params: { page, pageSize },
      signal,
    });
  },

  restore(id: string): Promise<PageDetail> {
    return httpClient.post<PageDetail>(`/api/pages/${id}/restore`);
  },

  delete(id: string): Promise<void> {
    return httpClient.delete<void>(`/api/pages/${id}`);
  },
};
