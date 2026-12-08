import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Service } from '@angular/core';
import type { Observable } from 'rxjs';

const BASE_URL = '/api/notebooks';

export type NotebookVisibility = 'private' | 'public';
export type NotebookRole = 'read' | 'write' | 'manage';

export interface NotebookSummary {
  id: string;
  ownerUserName: string;
  ownerDisplayName: string;
  slug: string;
  title: string;
  visibility: NotebookVisibility;
  updatedAtUtc: string;
  description: string | null;
  role: NotebookRole | null;
}

export interface Notebook extends Omit<NotebookSummary, 'role'> {
  createdAtUtc: string;
}

export interface NotebookShare {
  notebookId: string;
  recipient: string;
  role: NotebookRole;
  grantedAtUtc: string;
}

export interface AccessCodeStatus {
  isEnabled: boolean;
  code: string | null;
  createdAtUtc: string | null;
  updatedAtUtc: string | null;
}

export interface AccessCodeIssued {
  code: string;
  issuedAtUtc: string;
}

export interface NotebookPage {
  items: NotebookSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface CreateNotebookRequest {
  title: string;
  description: string | null;
  slug: string;
  visibility: NotebookVisibility;
}

export interface UpdateNotebookRequest {
  title: string;
  description: string | null;
}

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

@Service()
export class NotebookApi {
  private readonly http = inject(HttpClient);

  list(scope: NotebookScope, options: ListOptions): Observable<NotebookPage> {
    let params = new HttpParams().set('page', options.page).set('pageSize', options.pageSize);

    if (options.search) {
      params = params.set('search', options.search);
    }

    return this.http.get<NotebookPage>(SCOPE_PATHS[scope], { params });
  }

  get(id: string): Observable<Notebook> {
    return this.http.get<Notebook>(`${BASE_URL}/${id}`);
  }

  create(body: CreateNotebookRequest): Observable<Notebook> {
    return this.http.post<Notebook>(BASE_URL, body);
  }

  update(id: string, body: UpdateNotebookRequest): Observable<Notebook> {
    return this.http.put<Notebook>(`${BASE_URL}/${id}`, body);
  }

  changeVisibility(id: string, visibility: NotebookVisibility): Observable<Notebook> {
    return this.http.put<Notebook>(`${BASE_URL}/${id}/visibility`, { visibility });
  }

  trash(id: string): Observable<void> {
    return this.http.post<void>(`${BASE_URL}/${id}/trash`, null);
  }

  restore(id: string): Observable<Notebook> {
    return this.http.post<Notebook>(`${BASE_URL}/${id}/restore`, null);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE_URL}/${id}`);
  }

  rename(id: string, slug: string): Observable<Notebook> {
    return this.http.put<Notebook>(`${BASE_URL}/${id}/slug`, { slug });
  }

  listShares(id: string): Observable<NotebookShare[]> {
    return this.http.get<NotebookShare[]>(`${BASE_URL}/${id}/shares`);
  }

  share(id: string, recipient: string, role: NotebookRole): Observable<NotebookShare> {
    return this.http.post<NotebookShare>(`${BASE_URL}/${id}/shares`, { recipient, role });
  }

  revokeShare(id: string, recipient: string): Observable<void> {
    return this.http.delete<void>(`${BASE_URL}/${id}/shares/${encodeURIComponent(recipient)}`);
  }

  accessCodeStatus(id: string): Observable<AccessCodeStatus> {
    return this.http.get<AccessCodeStatus>(`${BASE_URL}/${id}/access-code`);
  }

  issueAccessCode(id: string): Observable<AccessCodeIssued> {
    return this.http.post<AccessCodeIssued>(`${BASE_URL}/${id}/access-code`, null);
  }

  disableAccessCode(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE_URL}/${id}/access-code`);
  }
}
