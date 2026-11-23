import { Component, computed, effect, inject, signal } from '@angular/core';
import {
  FormField,
  FormRoot,
  email,
  form,
  maxLength,
  minLength,
  readonly,
  required,
} from '@angular/forms/signals';
import type { ReadonlyFieldState } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import { AuthStore } from '@core/auth/auth-store';
import type { RegisterRequest } from '@core/api';
import type { ProblemDescription } from '@core/http/api-problem';
import { describeProblem } from '@core/http/api-problem';
import { Translator } from '@core/i18n/translator';

const MAX_EMAIL_LENGTH = 256;
const MAX_USER_NAME_LENGTH = 32;
const MAX_DISPLAY_NAME_LENGTH = 40;
const MIN_PASSWORD_LENGTH = 8;

@Component({
  selector: 'app-register',
  imports: [FormField, FormRoot, RouterLink],
  templateUrl: './register.html',
  host: { class: 'flex flex-1 flex-col' },
})
export class Register {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  protected readonly i18n = inject(Translator);

  protected readonly model = signal<RegisterRequest>({
    email: '',
    userName: '',
    displayName: '',
    password: '',
  });
  protected readonly problem = signal<ProblemDescription | null>(null);
  private readonly busy = signal(false);

  protected readonly form = form(
    this.model,
    (path) => {
      readonly(path.email, { when: () => this.busy() });
      readonly(path.userName, { when: () => this.busy() });
      readonly(path.displayName, { when: () => this.busy() });
      readonly(path.password, { when: () => this.busy() });

      required(path.email, { message: this.i18n.t('register.emailRequired') });
      email(path.email, { message: this.i18n.t('register.emailInvalid') });
      maxLength(path.email, MAX_EMAIL_LENGTH, {
        message: this.i18n.t('register.emailTooLong', { max: MAX_EMAIL_LENGTH }),
      });

      required(path.userName, { message: this.i18n.t('register.userNameRequired') });
      maxLength(path.userName, MAX_USER_NAME_LENGTH, {
        message: this.i18n.t('register.userNameTooLong', { max: MAX_USER_NAME_LENGTH }),
      });

      required(path.displayName, { message: this.i18n.t('register.displayNameRequired') });
      maxLength(path.displayName, MAX_DISPLAY_NAME_LENGTH, {
        message: this.i18n.t('register.displayNameTooLong', { max: MAX_DISPLAY_NAME_LENGTH }),
      });

      required(path.password, { message: this.i18n.t('register.passwordRequired') });
      minLength(path.password, MIN_PASSWORD_LENGTH, {
        message: this.i18n.t('register.passwordTooShort', { min: MIN_PASSWORD_LENGTH }),
      });
    },
    {
      submission: {
        action: async () => {
          this.problem.set(null);

          try {
            await this.auth.register(this.model());
            await this.router.navigateByUrl('/');
          } catch (error) {
            this.problem.set(describeProblem(error, this.i18n));
          }
        },
      },
    },
  );

  protected readonly emailError = computed(() => this.errorText(this.form.email()));
  protected readonly userNameError = computed(() => this.errorText(this.form.userName()));
  protected readonly displayNameError = computed(() => this.errorText(this.form.displayName()));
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
