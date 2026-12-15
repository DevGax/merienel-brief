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
      await this.auth.login(email, password);
      await this.router.navigateByUrl(safeReturnUrl(this.volver()));
    } catch (error) {
      const problem = problemOf(error);
      this.notVerified.set(problemCode(problem) === 'email-not-verified');
      this.failure.set(problemMessage(problem, 'No hemos podido iniciar sesión.'));
    } finally {
      this.busy.set(false);
    }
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
