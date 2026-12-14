import type {
  ApproveOAuthAuthorizationRequest,
  ApproveOAuthAuthorizationResponse,
  OAuthAuthorizationContextResponse,
  OAuthGrantResponse,
} from '@core/api';
import { httpClient } from '@core/http/http-client';

const BASE_URL = '/api/oauth';

export const oauthApi = {
  getContext(search: string): Promise<OAuthAuthorizationContextResponse> {
    const query = search.startsWith('?') ? search : search ? `?${search}` : '';
    return httpClient.get<OAuthAuthorizationContextResponse>(`${BASE_URL}/authorize/context${query}`);
  },

  approve(body: ApproveOAuthAuthorizationRequest): Promise<ApproveOAuthAuthorizationResponse> {
    return httpClient.post<ApproveOAuthAuthorizationResponse>(`${BASE_URL}/authorize/approve`, body);
  },

  listGrants(): Promise<OAuthGrantResponse[]> {
    return httpClient.get<OAuthGrantResponse[]>(`${BASE_URL}/grants`);
  },

  revokeGrant(familyId: string): Promise<void> {
    return httpClient.delete<void>(`${BASE_URL}/grants/${familyId}`);
  },

  deleteGrantHistory(familyId: string): Promise<void> {
    return httpClient.delete<void>(`${BASE_URL}/grants/${familyId}/history`);
  },
};
