import type { ReactNode } from 'react';
import { Modal } from './Modal';

export interface ConfirmModalProps {
  title: string;
  subtitle?: string | null;
  body: ReactNode;
  cancelLabel: string;
  confirmLabel: string;
  confirmTone?: 'filled' | 'danger';
  pending?: boolean;
  error?: ReactNode;
  onCancel: () => void;
  onConfirm: () => void;
}

export function ConfirmModal({
  title,
  subtitle = null,
  body,
  cancelLabel,
  confirmLabel,
  confirmTone = 'filled',
  pending = false,
  error,
  onCancel,
  onConfirm,
}: ConfirmModalProps) {
  return (
    <Modal title={title} subtitle={subtitle} onClose={onCancel}>
      <div className="flex flex-col gap-4">
        {typeof body === 'string' ? <p className="text-sm text-muted">{body}</p> : body}
        {error}
        <div className="flex justify-end gap-2">
          <button type="button" className="btn btn--text" disabled={pending} onClick={onCancel}>
            {cancelLabel}
          </button>
          <button
            type="button"
            className={`btn ${confirmTone === 'danger' ? 'btn--danger' : 'btn--filled'}`}
            disabled={pending}
            onClick={onConfirm}
          >
            {confirmLabel}
          </button>
        </div>
      </div>
    </Modal>
  );
}
