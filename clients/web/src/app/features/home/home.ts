import { Component, inject, signal, viewChild } from '@angular/core';
import type { ElementRef } from '@angular/core';
import { Translator } from '@core/i18n/translator';

@Component({
  selector: 'app-home',
  templateUrl: './home.html',
  host: { class: 'flex flex-1 flex-col', '(document:keydown)': 'onKeydown($event)' },
})
export class Home {
  protected readonly i18n = inject(Translator);

  private readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('searchInput');

  protected readonly query = signal('');
  protected readonly notice = signal<string | null>(null);

  protected onKeydown(event: KeyboardEvent): void {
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
    this.notice.set(null);
  }

  protected clear(): void {
    this.query.set('');
    this.notice.set(null);
    this.searchInput()?.nativeElement.focus();
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    this.notice.set(this.i18n.t('home.searchUnavailable'));
  }
}
