import {
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { describeProblem } from '@core/http/api-problem';
import type { ProblemDescription } from '@core/http/api-problem';
import { Translator } from '@core/i18n/translator';
import type { MessageKey } from '@core/i18n/translator';
import { NotebookApi } from '@core/notebooks/notebook-api';
import type {
  AccessCodeStatus,
  NotebookRole,
  NotebookShare,
  NotebookSummary,
} from '@core/notebooks/notebook-api';
import { firstValueFrom } from 'rxjs';
import { Modal } from './modal';

export type PanelMode = 'slug' | 'share' | 'code';

export const ROLE_KEYS: Readonly<Record<NotebookRole, MessageKey>> = {
  read: 'notebooks.roleRead',
  write: 'notebooks.roleWrite',
  manage: 'notebooks.roleManage',
};

const MAX_SLUG = 60;
const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

@Component({
  selector: 'app-notebook-panel',
  imports: [Modal],
  templateUrl: './notebook-panel.html',
})
export class NotebookPanel {
  protected readonly i18n = inject(Translator);
  private readonly api = inject(NotebookApi);

  readonly notebook = input.required<NotebookSummary>();
  readonly mode = input.required<PanelMode>();
  readonly closed = output();
  readonly changed = output();

  protected readonly maxSlug = MAX_SLUG;
  protected readonly roles: readonly NotebookRole[] = ['read', 'write', 'manage'];

  protected readonly failure = signal<ProblemDescription | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);

  protected readonly slug = signal('');
  protected readonly slugSubmitted = signal(false);

  protected readonly shares = signal<NotebookShare[]>([]);
  protected readonly recipient = signal('');
  protected readonly role = signal<NotebookRole>('read');

  protected readonly codeStatus = signal<AccessCodeStatus | null>(null);
  protected readonly issuedCode = signal<string | null>(null);
  protected readonly activeCode = computed(
    () => this.issuedCode() ?? this.codeStatus()?.code ?? null,
  );
  protected readonly copied = signal(false);

  constructor() {
    effect(() => {
      const notebook = this.notebook();
      const mode = this.mode();

      untracked(() => {
        this.failure.set(null);
        this.issuedCode.set(null);
        this.copied.set(false);
        this.slugSubmitted.set(false);
        this.slug.set(notebook.slug);

        if (mode === 'share') {
          void this.loadShares();
        } else if (mode === 'code') {
          void this.loadCode();
        }
      });
    });
  }

  protected title(): string {
    const keys = {
      slug: 'notebooks.panelSlug',
      share: 'notebooks.panelShare',
      code: 'notebooks.panelCode',
    } as const;

    return this.i18n.t(keys[this.mode()]);
  }

  protected roleLabel(role: NotebookRole): string {
    return this.i18n.t(ROLE_KEYS[role]);
  }

  protected slugValid(): boolean {
    const value = this.slug().trim();

    return value.length <= MAX_SLUG && SLUG_PATTERN.test(value);
  }

  protected onSlug(event: Event): void {
    this.slug.set((event.target as HTMLInputElement).value);
  }

  protected onRecipient(event: Event): void {
    this.recipient.set((event.target as HTMLInputElement).value);
  }

  protected onRole(event: Event): void {
    this.role.set((event.target as HTMLSelectElement).value as NotebookRole);
  }

  protected async saveSlug(event: Event): Promise<void> {
    event.preventDefault();
    this.slugSubmitted.set(true);

    if (!this.slugValid()) {
      return;
    }

    await this.run(async () => {
      await firstValueFrom(this.api.rename(this.notebook().id, this.slug().trim()));
      this.changed.emit();
      this.closed.emit();
    });
  }

  protected async addShare(event: Event): Promise<void> {
    event.preventDefault();
    const recipient = this.recipient().trim();

    if (!recipient) {
      return;
    }

    await this.run(async () => {
      await firstValueFrom(this.api.share(this.notebook().id, recipient, this.role()));
      this.recipient.set('');
      await this.loadShares();
    });
  }

  protected async revoke(share: NotebookShare): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.api.revokeShare(this.notebook().id, share.recipient));
      await this.loadShares();
    });
  }

  protected async issueCode(): Promise<void> {
    await this.run(async () => {
      const issued = await firstValueFrom(this.api.issueAccessCode(this.notebook().id));

      this.issuedCode.set(issued.code);
      this.copied.set(false);
      await this.loadCode();
    });
  }

  protected async disableCode(): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.api.disableAccessCode(this.notebook().id));
      this.issuedCode.set(null);
      this.copied.set(false);
      await this.loadCode();
    });
  }

  protected async copyCode(): Promise<void> {
    const code = this.activeCode();

    if (code === null) {
      return;
    }

    try {
      await navigator.clipboard.writeText(code);
      this.copied.set(true);
    } catch {
      this.copied.set(false);
    }
  }

  protected formatDate(value: string | null): string {
    return value
      ? new Date(value).toLocaleDateString(this.i18n.locale() === 'zh' ? 'zh-CN' : 'en-US', {
          year: 'numeric',
          month: 'short',
          day: 'numeric',
        })
      : '';
  }

  private async loadShares(): Promise<void> {
    const id = this.notebook().id;

    this.loading.set(true);

    try {
      const shares = await firstValueFrom(this.api.listShares(id));

      if (this.notebook().id === id) {
        this.shares.set(shares);
      }
    } catch (error) {
      this.failure.set(describeProblem(error, this.i18n));
    } finally {
      this.loading.set(false);
    }
  }

  private async loadCode(): Promise<void> {
    const id = this.notebook().id;

    this.loading.set(true);

    try {
      const status = await firstValueFrom(this.api.accessCodeStatus(id));

      if (this.notebook().id === id) {
        this.codeStatus.set(status);
      }
    } catch (error) {
      this.failure.set(describeProblem(error, this.i18n));
    } finally {
      this.loading.set(false);
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    if (this.busy()) {
      return;
    }

    this.busy.set(true);
    this.failure.set(null);

    try {
      await action();
    } catch (error) {
      this.failure.set(describeProblem(error, this.i18n));
    } finally {
      this.busy.set(false);
    }
  }
}
