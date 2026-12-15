import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { problemMessage, problemOf } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { fieldError } from '../../shared/forms/field-error';

type State = 'verifying' | 'verified' | 'failed';

@Component({
  selector: 'mb-verify-email',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="kicker">Cuenta</p>
    @switch (state()) {
      @case ('verifying') {
        <h1>Confirmando tu correo…</h1>
        <p role="status">Un momento.</p>
      }
      @case ('verified') {
        <h1>Correo confirmado</h1>
        <p class="deck">Tu cuenta ya está activa.</p>
        <p><a class="button" routerLink="/entrar">Entrar</a></p>
      }
      @default {
        <h1>El enlace no es válido</h1>
        <p class="deck">Puede que haya caducado o que ya lo hayas usado. Pide uno nuevo:</p>
        <form class="form" [formGroup]="form" (ngSubmit)="resend()" novalidate>
          <div class="field">
            <label for="v-email">Correo electrónico</label>
            <input
              id="v-email"
              type="email"
              formControlName="email"
              autocomplete="email"
              [attr.aria-invalid]="!!error()"
              [attr.aria-describedby]="error() ? 'v-email-e' : null"
            />
            @if (error(); as message) {
              <p class="error" id="v-email-e">{{ message }}</p>
            }
          </div>
          <p class="form-status" role="status">{{ notice() }}</p>
          <div class="actions">
            <button class="button" type="submit" [disabled]="busy()">Enviar un enlace nuevo</button>
          </div>
        </form>
      }
    }
  `,
  styleUrl: './account-page.css',
})
export class VerifyEmail implements OnInit {
  private readonly auth = inject(AuthService);

  /** Parámetros del enlace del correo: usuario y token. */
  readonly u = input<string>();
  readonly t = input<string>();

  protected readonly state = signal<State>('verifying');
  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly notice = signal('');

  async ngOnInit(): Promise<void> {
    const userId = this.u();
    const token = this.t();
    if (!userId || !token) {
      this.state.set('failed');
      return;
    }
    try {
      await this.auth.verifyEmail(userId, token);
      this.state.set('verified');
    } catch {
      this.state.set('failed');
    }
  }

  protected error(): string | null {
    const control = this.form.controls.email;
    return fieldError(control, this.submitted() || control.touched);
  }

  protected async resend(): Promise<void> {
    this.submitted.set(true);
    if (this.form.invalid) return;
    this.busy.set(true);
    try {
      await this.auth.resendVerification(this.form.controls.email.value);
      this.notice.set(
        'Si hay una cuenta pendiente con ese correo, recibirás un enlace nuevo en unos minutos.',
      );
    } catch (error) {
      this.notice.set(problemMessage(problemOf(error), 'No hemos podido enviar el correo.'));
    } finally {
      this.busy.set(false);
    }
  }
}
