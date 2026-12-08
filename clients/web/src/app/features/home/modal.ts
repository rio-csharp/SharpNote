import { Component, inject, input, output } from '@angular/core';
import { Translator } from '@core/i18n/translator';

@Component({
  selector: 'app-modal',
  host: { '(document:keydown.escape)': 'closed.emit()' },
  template: `
    <div
      class="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/40 p-4 backdrop-blur-sm sm:items-center"
      (mousedown)="onBackdrop($event)"
    >
      <div
        class="my-auto w-full max-w-lg rounded-3xl bg-linear-to-br from-brand-1/45 via-brand-2/30 to-brand-3/45 p-px shadow-[0_28px_60px_-32px_rgba(91,75,214,0.55)]"
        role="dialog"
        aria-modal="true"
        [attr.aria-label]="title()"
      >
        <div class="flex flex-col gap-4 rounded-[23px] bg-elevated p-5 backdrop-blur-md">
          <div class="flex items-start gap-3">
            <div class="min-w-0 flex-1">
              <h2 class="text-lg font-semibold tracking-tight text-ink">{{ title() }}</h2>
              @if (subtitle()) {
                <p class="truncate text-xs text-muted">{{ subtitle() }}</p>
              }
            </div>
            <button
              class="btn btn--icon"
              type="button"
              (click)="closed.emit()"
              [attr.aria-label]="i18n.t('notebooks.close')"
            >
              <svg
                class="h-4 w-4"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linecap="round"
                aria-hidden="true"
              >
                <path d="M18 6 6 18M6 6l12 12" />
              </svg>
            </button>
          </div>

          <ng-content />
        </div>
      </div>
    </div>
  `,
})
export class Modal {
  protected readonly i18n = inject(Translator);

  readonly title = input.required<string>();
  readonly subtitle = input<string | null>(null);
  readonly closed = output();

  protected onBackdrop(event: MouseEvent): void {
    if (event.target === event.currentTarget) {
      this.closed.emit();
    }
  }
}
