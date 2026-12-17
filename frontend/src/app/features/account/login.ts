import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';

import { problemCode, problemMessage, problemOf } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { safeReturnUrl } from '../../core/auth/return-url';
import { fieldError } from '../../shared/forms/field-error';

@Component({
  selector: 'mb-login',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="kicker">Cuenta</p>
    @if (challenge(); as pending) {
      <h1>Verificación en dos pasos</h1>
      <p class="deck">Escribe el código de 6 dígitos que muestra tu app de autenticación.</p>
      <form class="form" [formGroup]="codeForm" (ngSubmit)="submitCode()" novalidate>
        <div class="field">
          <label for="l-code">Código</label>
          <input
            id="l-code"
            type="text"
            name="code"
            inputmode="numeric"
            autocomplete="one-time-code"
            maxlength="32"
            formControlName="code"
            aria-describedby="l-code-h"
            [attr.aria-invalid]="!!codeFailure()"
          />
          <p class="hint" id="l-code-h">
            ¿No tienes el móvil? Escribe uno de tus códigos de recuperación (por ejemplo,
            ABCDE-12345). Cada uno sirve una sola vez.
          </p>
        </div>
        <p class="form-status is-error" role="alert">{{ codeFailure() }}</p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy()">Verificar</button>
          <button type="button" class="link-button" (click)="restart()" [disabled]="busy()">
            Volver a escribir la contraseña
          </button>
        </div>
      </form>
    } @else {
      <h1>Entra en tu cuenta</h1>
      <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="field">
          <label for="l-email">Correo electrónico</label>
          <input
            id="l-email"
            type="email"
            formControlName="email"
            autocomplete="email"
            [attr.aria-invalid]="!!error('email')"
            [attr.aria-describedby]="error('email') ? 'l-email-e' : null"
          />
          @if (error('email'); as message) {
            <p class="error" id="l-email-e">{{ message }}</p>
          }
        </div>
        <div class="field">
          <label for="l-password">Contraseña</label>
          <input
            id="l-password"
            [type]="showPassword() ? 'text' : 'password'"
            formControlName="password"
            autocomplete="current-password"
            [attr.aria-invalid]="!!error('password')"
            [attr.aria-describedby]="error('password') ? 'l-password-e' : null"
          />
          @if (error('password'); as message) {
            <p class="error" id="l-password-e">{{ message }}</p>
          }
          <label class="choice"
            ><input type="checkbox" (change)="showPassword.set(!showPassword())" /> Mostrar
            contraseña</label
          >
        </div>
        <div class="form-status is-error" role="alert">
          @if (failure()) {
            {{ failure() }}
            @if (notVerified()) {
              <button type="button" class="link-button" (click)="resend()" [disabled]="busy()">
                Reenviar el correo de confirmación
              </button>
            }
          }
        </div>
        <p class="form-status" role="status">{{ notice() }}</p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy()">Entrar</button>
          <a routerLink="/recuperar-contrasena">He olvidado mi contraseña</a>
        </div>
      </form>
      <p class="aside">¿Aún no tienes cuenta? <a routerLink="/registro">Créala en un minuto</a>.</p>
    }
  `,
  styleUrl: './account-page.css',
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** Ruta a la que volver tras entrar (query param `volver`). */
  readonly volver = input<string>();

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly failure = signal('');
  protected readonly notice = signal('');
  protected readonly notVerified = signal(false);
  protected readonly showPassword = signal(false);
  /** Reto del segundo paso, si la cuenta tiene verificación en dos pasos. */
  protected readonly challenge = signal<string | null>(null);
  protected readonly codeForm = inject(NonNullableFormBuilder).group({ code: [''] });
  protected readonly codeFailure = signal('');

  protected error(name: keyof typeof this.form.controls): string | null {
    const control = this.form.controls[name];
    return fieldError(control, this.submitted() || control.touched);
  }

  protected async submit(): Promise<void> {
    this.submitted.set(true);
    this.failure.set('');
    this.notice.set('');
    this.notVerified.set(false);
    if (this.form.invalid) return;
    this.busy.set(true);
    const { email, password } = this.form.getRawValue();
    try {
      const step = await this.auth.login(email, password);
      if (step.kind === 'mfa') {
        this.challenge.set(step.challenge);
        this.form.controls.password.reset();
        return;
      }
      await this.router.navigateByUrl(safeReturnUrl(this.volver()));
    } catch (error) {
      const problem = problemOf(error);
      this.notVerified.set(problemCode(problem) === 'email-not-verified');
      this.failure.set(problemMessage(problem, 'No hemos podido iniciar sesión.'));
    } finally {
      this.busy.set(false);
    }
  }

  protected async submitCode(): Promise<void> {
    const challenge = this.challenge();
    const code = this.codeForm.controls.code.value.trim();
    this.codeFailure.set('');
    if (!challenge) return;
    if (!code) {
      this.codeFailure.set('Escribe el código.');
      return;
    }
    this.busy.set(true);
    try {
      await this.auth.loginWithCode(challenge, code);
      await this.router.navigateByUrl(safeReturnUrl(this.volver()));
    } catch (error) {
      this.codeForm.reset();
      this.codeFailure.set(problemMessage(problemOf(error), 'El código no es válido.'));
    } finally {
      this.busy.set(false);
    }
  }

  protected restart(): void {
    this.challenge.set(null);
    this.codeForm.reset();
    this.codeFailure.set('');
  }

  protected async resend(): Promise<void> {
    this.busy.set(true);
    try {
      await this.auth.resendVerification(this.form.controls.email.value);
      this.failure.set('');
      this.notVerified.set(false);
      this.notice.set('Te hemos enviado un nuevo enlace de confirmación. Revisa tu correo.');
    } catch (error) {
      this.failure.set(problemMessage(problemOf(error), 'No hemos podido reenviar el correo.'));
    } finally {
      this.busy.set(false);
    }
  }
}
