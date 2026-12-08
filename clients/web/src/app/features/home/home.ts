import { Component, DestroyRef, computed, effect, inject, signal, viewChild } from '@angular/core';
import type { ElementRef } from '@angular/core';
import { AuthStore } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import type { ProblemDescription } from '@core/http/api-problem';
import { Translator } from '@core/i18n/translator';
import type { MessageKey } from '@core/i18n/translator';
import { Modal } from './modal';
import { NotebookPanel, ROLE_KEYS } from './notebook-panel';
import type { PanelMode } from './notebook-panel';
import { NotebookApi } from '@core/notebooks/notebook-api';
import type {
  NotebookPage,
  NotebookRole,
  NotebookScope,
  NotebookSummary,
  NotebookVisibility,
} from '@core/notebooks/notebook-api';
import { firstValueFrom } from 'rxjs';
import type { Observable } from 'rxjs';

const PAGE_SIZE = 12;
const SEARCH_DELAY_MS = 300;
const MAX_TITLE = 120;
const MAX_DESCRIPTION = 2000;
const MAX_SLUG = 60;
const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

interface Tab {
  scope: NotebookScope;
  label: MessageKey;
  needsAccount: boolean;
}

const TABS: readonly Tab[] = [
  { scope: 'public', label: 'notebooks.tabPublic', needsAccount: false },
  { scope: 'shared', label: 'notebooks.tabShared', needsAccount: true },
  { scope: 'mine', label: 'notebooks.tabMine', needsAccount: true },
  { scope: 'trash', label: 'notebooks.tabTrash', needsAccount: true },
];

const EMPTY_KEYS: Readonly<Record<NotebookScope, MessageKey>> = {
  public: 'notebooks.emptyPublic',
  shared: 'notebooks.emptyShared',
  mine: 'notebooks.emptyMine',
  trash: 'notebooks.emptyTrash',
};

function slugify(value: string): string {
  return value
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, MAX_SLUG)
    .replace(/-+$/g, '');
}

@Component({
  selector: 'app-home',
  imports: [Modal, NotebookPanel],
  templateUrl: './home.html',
  host: {
    class: 'flex flex-1 flex-col',
    '(document:keydown)': 'onKeydown($event)',
    '(document:click)': 'onDocumentClick($event)',
  },
})
export class Home {
  protected readonly i18n = inject(Translator);
  private readonly auth = inject(AuthStore);
  private readonly api = inject(NotebookApi);
  private readonly destroyRef = inject(DestroyRef);

  private readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('searchInput');

  protected readonly signedIn = this.auth.isAuthenticated;
  protected readonly maxTitle = MAX_TITLE;
  protected readonly maxDescription = MAX_DESCRIPTION;
  protected readonly maxSlug = MAX_SLUG;
  protected readonly visibilities: readonly NotebookVisibility[] = ['private', 'public'];

  protected readonly scope = signal<NotebookScope>('public');
  protected readonly query = signal('');
  protected readonly page = signal(1);
  protected readonly result = signal<NotebookPage | null>(null);
  protected readonly loading = signal(false);
  protected readonly loadFailure = signal<ProblemDescription | null>(null);
  protected readonly actionFailure = signal<ProblemDescription | null>(null);
  protected readonly busyId = signal<string | null>(null);
  protected readonly confirmingId = signal<string | null>(null);
  protected readonly menuId = signal<string | null>(null);
  protected readonly panel = signal<{ notebook: NotebookSummary; mode: PanelMode } | null>(null);

  protected readonly form = signal<'create' | 'edit' | null>(null);
  protected readonly editingId = signal<string | null>(null);
  protected readonly formTitle = signal('');
  protected readonly formDescription = signal('');
  protected readonly formSlug = signal('');
  protected readonly formVisibility = signal<NotebookVisibility>('private');
  protected readonly formLoading = signal(false);
  protected readonly formSaving = signal(false);
  protected readonly formSubmitted = signal(false);
  protected readonly formFailure = signal<ProblemDescription | null>(null);

  protected readonly tabs = computed(() =>
    TABS.filter((tab) => !tab.needsAccount || this.signedIn()),
  );
  protected readonly items = computed(() => this.result()?.items ?? []);
  protected readonly totalPages = computed(() => this.result()?.totalPages ?? 0);
  protected readonly emptyKey = computed<MessageKey>(() =>
    this.query().trim() ? 'notebooks.emptySearch' : EMPTY_KEYS[this.scope()],
  );

  protected readonly titleError = computed<string | null>(() => {
    const value = this.formTitle().trim();

    if (!this.formSubmitted() && !value) {
      return null;
    }

    if (!value) {
      return this.i18n.t('notebooks.titleRequired');
    }

    return value.length > MAX_TITLE
      ? this.i18n.t('notebooks.titleTooLong', { max: MAX_TITLE })
      : null;
  });

  protected readonly descriptionError = computed<string | null>(() =>
    this.formDescription().trim().length > MAX_DESCRIPTION
      ? this.i18n.t('notebooks.descriptionTooLong', { max: MAX_DESCRIPTION })
      : null,
  );

  protected readonly slugError = computed<string | null>(() => {
    const value = this.formSlug().trim();

    if (!this.formSubmitted() && !value) {
      return null;
    }

    return value.length <= MAX_SLUG && SLUG_PATTERN.test(value)
      ? null
      : this.i18n.t('notebooks.slugInvalid', { max: MAX_SLUG });
  });

  private searchTimer: ReturnType<typeof setTimeout> | null = null;
  private slugTouched = false;
  private loadSequence = 0;

  constructor() {
    this.destroyRef.onDestroy(() => this.cancelSearchTimer());

    effect(() => {
      if (!this.signedIn() && this.scope() !== 'public') {
        this.selectScope('public');
        this.closeForm();
      }
    });

    void this.load();
  }

  protected onDocumentClick(event: Event): void {
    if (this.menuId() !== null && !(event.target as HTMLElement).closest('[data-card-menu]')) {
      this.menuId.set(null);
    }
  }

  protected toggleMenu(id: string): void {
    this.menuId.set(this.menuId() === id ? null : id);
  }

  protected canEdit(notebook: NotebookSummary): boolean {
    return this.scope() === 'mine' || (this.scope() === 'shared' && notebook.role !== 'read');
  }

  protected hasMenu(notebook: NotebookSummary): boolean {
    return this.scope() === 'trash' || this.canEdit(notebook);
  }

  protected openPanel(notebook: NotebookSummary, mode: PanelMode): void {
    this.menuId.set(null);
    this.closeForm();
    this.panel.set({ notebook, mode });
  }

  protected closePanel(): void {
    this.panel.set(null);
  }

  protected onPanelChanged(): void {
    void this.load();
  }

  protected roleLabel(role: NotebookRole | null): string {
    return role ? this.i18n.t(ROLE_KEYS[role]) : '';
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape' && this.menuId() !== null) {
      this.menuId.set(null);
      return;
    }

    const active = document.activeElement;
    const typing =
      active instanceof HTMLInputElement ||
      active instanceof HTMLTextAreaElement ||
      (active instanceof HTMLElement && active.isContentEditable);
    const shortcut =
      event.key === '/' || ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k');

    if (typing || !shortcut) {
      return;
    }

    event.preventDefault();
    this.searchInput()?.nativeElement.focus();
  }

  protected onInput(event: Event): void {
    this.query.set((event.target as HTMLInputElement).value);
    this.cancelSearchTimer();
    this.searchTimer = setTimeout(() => this.applySearch(), SEARCH_DELAY_MS);
  }

  protected clear(): void {
    this.cancelSearchTimer();
    this.query.set('');
    this.searchInput()?.nativeElement.focus();
    this.applySearch();
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    this.cancelSearchTimer();
    this.applySearch();
  }

  protected selectScope(scope: NotebookScope): void {
    if (this.scope() === scope) {
      return;
    }

    this.scope.set(scope);
    this.page.set(1);
    this.confirmingId.set(null);
    this.menuId.set(null);
    this.panel.set(null);
    this.actionFailure.set(null);
    void this.load();
  }

  protected goTo(page: number): void {
    this.page.set(page);
    void this.load();
  }

  protected retry(): void {
    void this.load();
  }

  protected openCreate(): void {
    this.panel.set(null);
    this.resetForm();
    this.form.set('create');
    this.formVisibility.set('private');
  }

  protected openEdit(notebook: NotebookSummary): void {
    this.menuId.set(null);
    this.panel.set(null);
    this.resetForm();
    this.form.set('edit');
    this.editingId.set(notebook.id);
    this.formTitle.set(notebook.title);
    this.formDescription.set(notebook.description ?? '');
  }

  protected closeForm(): void {
    this.form.set(null);
    this.editingId.set(null);
  }

  protected onFormTitle(event: Event): void {
    const value = (event.target as HTMLInputElement).value;

    this.formTitle.set(value);

    if (this.form() === 'create' && !this.slugTouched) {
      this.formSlug.set(slugify(value));
    }
  }

  protected onFormSlug(event: Event): void {
    this.slugTouched = true;
    this.formSlug.set((event.target as HTMLInputElement).value);
  }

  protected onFormDescription(event: Event): void {
    this.formDescription.set((event.target as HTMLTextAreaElement).value);
  }

  protected async submitForm(event: Event): Promise<void> {
    event.preventDefault();
    this.formSubmitted.set(true);
    this.formFailure.set(null);

    const creating = this.form() === 'create';
    const invalid =
      this.titleError() !== null ||
      this.descriptionError() !== null ||
      (creating && this.slugError() !== null);

    if (invalid || this.formLoading() || this.formSaving()) {
      return;
    }

    const title = this.formTitle().trim();
    const description = this.formDescription().trim() || null;
    const id = this.editingId();

    this.formSaving.set(true);

    try {
      if (creating) {
        await firstValueFrom(
          this.api.create({
            title,
            description,
            slug: this.formSlug().trim(),
            visibility: this.formVisibility(),
          }),
        );
        this.scope.set('mine');
        this.page.set(1);
      } else if (id) {
        await firstValueFrom(this.api.update(id, { title, description }));
      }

      this.closeForm();
      await this.load();
    } catch (error) {
      this.formFailure.set(describeProblem(error, this.i18n));
    } finally {
      this.formSaving.set(false);
    }
  }

  protected toggleVisibility(notebook: NotebookSummary): Promise<void> {
    const next: NotebookVisibility = notebook.visibility === 'public' ? 'private' : 'public';

    return this.act(notebook.id, () => this.api.changeVisibility(notebook.id, next));
  }

  protected trash(notebook: NotebookSummary): Promise<void> {
    return this.act(notebook.id, () => this.api.trash(notebook.id));
  }

  protected restore(notebook: NotebookSummary): Promise<void> {
    return this.act(notebook.id, () => this.api.restore(notebook.id));
  }

  protected askDelete(notebook: NotebookSummary): void {
    this.menuId.set(null);
    this.confirmingId.set(notebook.id);
  }

  protected cancelDelete(): void {
    this.confirmingId.set(null);
  }

  protected deleteForever(notebook: NotebookSummary): Promise<void> {
    return this.act(notebook.id, () => this.api.delete(notebook.id));
  }

  protected formatDate(value: string): string {
    return new Date(value).toLocaleDateString(this.i18n.locale() === 'zh' ? 'zh-CN' : 'en-US', {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
    });
  }

  private async act(id: string, call: () => Observable<unknown>): Promise<void> {
    this.menuId.set(null);

    if (this.busyId() !== null) {
      return;
    }

    this.busyId.set(id);
    this.actionFailure.set(null);
    this.confirmingId.set(null);

    try {
      await firstValueFrom(call());
      await this.load();
    } catch (error) {
      this.actionFailure.set(describeProblem(error, this.i18n));
    } finally {
      this.busyId.set(null);
    }
  }

  private applySearch(): void {
    this.page.set(1);
    void this.load();
  }

  private cancelSearchTimer(): void {
    if (this.searchTimer !== null) {
      clearTimeout(this.searchTimer);
      this.searchTimer = null;
    }
  }

  private resetForm(): void {
    this.editingId.set(null);
    this.formTitle.set('');
    this.formDescription.set('');
    this.formSlug.set('');
    this.formLoading.set(false);
    this.formSaving.set(false);
    this.formSubmitted.set(false);
    this.formFailure.set(null);
    this.slugTouched = false;
  }

  private async load(): Promise<void> {
    const sequence = ++this.loadSequence;

    this.loading.set(true);
    this.loadFailure.set(null);

    try {
      const page = await firstValueFrom(
        this.api.list(this.scope(), {
          search: this.query().trim(),
          page: this.page(),
          pageSize: PAGE_SIZE,
        }),
      );

      if (sequence !== this.loadSequence) {
        return;
      }

      if (page.items.length === 0 && page.page > 1) {
        this.page.set(Math.max(1, page.totalPages));
        await this.load();
        return;
      }

      this.result.set(page);
    } catch (error) {
      if (sequence === this.loadSequence) {
        this.result.set(null);
        this.loadFailure.set(describeProblem(error, this.i18n));
      }
    } finally {
      if (sequence === this.loadSequence) {
        this.loading.set(false);
      }
    }
  }
}
