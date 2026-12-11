import type { PersonalAccessTokenScope } from '@core/api';
import type { MessageKey } from '@core/i18n/translator';

export const DEFAULT_TOKEN_SCOPE = 'write';

export const TOKEN_PERMISSIONS = {
  read: { label: 'tokens.scopeRead', description: 'tokens.scopeReadDescription' },
  write: { label: 'tokens.scopeWrite', description: 'tokens.scopeWriteDescription' },
  manage: { label: 'tokens.scopeManage', description: 'tokens.scopeManageDescription' },
} as const satisfies Record<
  PersonalAccessTokenScope,
  { label: MessageKey; description: MessageKey }
>;

export const TOKEN_SCOPES = ['read', 'write', 'manage'] as const;

export const toMcpScope = (tier: PersonalAccessTokenScope) => `mcp:${tier}`;

export const getGrantedTier = (scopes: readonly string[]) =>
  [...TOKEN_SCOPES].reverse().find((tier) => scopes.includes(toMcpScope(tier)));
