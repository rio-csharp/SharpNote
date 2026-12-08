import type { MessageKey } from '@core/i18n/translator';
import type { NotebookRole } from '@core/notebooks/notebook-api';

export type PanelMode = 'slug' | 'share' | 'code';

export const ROLE_KEYS: Readonly<Record<NotebookRole, MessageKey>> = {
  read: 'notebooks.roleRead',
  write: 'notebooks.roleWrite',
  manage: 'notebooks.roleManage',
};
