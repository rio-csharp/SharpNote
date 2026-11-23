import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormField, FormRoot, form, readonly, required } from '@angular/forms/signals';
import type { ReadonlyFieldState } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import { AuthStore } from '@core/auth/auth-store';
import type { LoginRequest } from '@core/api';
import { describeProblem } from '@core/http/api-problem';
import type { ProblemDescription } from '@core/http/api-problem';
import { Translator } from '@core/i18n/translator';

@Component({
  selector: 'app-login',
  imports: [FormField, FormRoot, RouterLink],
  templateUrl: './login.html',
  host: { class: 'flex flex-1 flex-col' },
})
export class Login {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  protected readonly i18n = inject(Translator);

  protected readonly returnUrl = input('/');
  protected readonly reason = input<string | undefined>(undefined);
  protected readonly model = signal<LoginRequest>({ identifier: '', password: '' });
  protected readonly problem = signal<ProblemDescription | null>(null);
  protected readonly expired = computed(() => this.reason() === 'expired');
  // `//host` is protocol-relative, so a leading slash alone does not keep the redirect in-app.
  // The router binds `undefined` to an input whose key a later navigation dropped, so the default
  // above is not enough on its own.
  private readonly destination = computed(() => {
    const url = this.returnUrl() ?? '/';

    return url.startsWith('/') && !url.startsWith('//') ? url : '/';
  });
  private readonly busy = signal(false);

  protected readonly form = form(
    this.model,
    (path) => {
      readonly(path.identifier, { when: () => this.busy() });
      readonly(path.password, { when: () => this.busy() });

      required(path.identifier, { message: this.i18n.t('login.identifierRequired') });
      required(path.password, { message: this.i18n.t('login.passwordRequired') });
    },
    {
      submission: {
        action: async () => {
          this.problem.set(null);

          try {
            await this.auth.login(this.model());
            await this.router.navigateByUrl(this.destination());
          } catch (error) {
            this.problem.set(describeProblem(error, this.i18n));
          }
        },
      },
    },
  );

  protected readonly identifierError = computed(() => this.errorText(this.form.identifier()));
  protected readonly passwordError = computed(() => this.errorText(this.form.password()));

  constructor() {
    effect(() => this.busy.set(this.form().submitting()));
  }

  private errorText(state: ReadonlyFieldState<unknown>): string | null {
    if (!state.touched() || !state.invalid()) {
      return null;
    }

    return state.errors()[0]?.message ?? this.i18n.t('error.checkField');
  }
}
