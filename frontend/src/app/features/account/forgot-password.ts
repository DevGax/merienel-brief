import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { problemMessage, problemOf } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { fieldError } from '../../shared/forms/field-error';

@Component({
  selector: 'mb-forgot-password',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="kicker">Cuenta</p>
    <h1>Recupera tu contraseña</h1>
    @if (sent()) {
      <p class="form-status" role="status">
        Si hay una cuenta con ese correo, te llegará un enlace para elegir una contraseña nueva.
        Caduca en 24 horas.
      </p>
      <p class="aside"><a routerLink="/entrar">Volver a la página de acceso</a></p>
    } @else {
      <p class="deck">Escribe el correo de tu cuenta y te enviaremos un enlace.</p>
      <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="field">
          <label for="f-email">Correo electrónico</label>
          <input
            id="f-email"
            type="email"
            formControlName="email"
            autocomplete="email"
            [attr.aria-invalid]="!!error()"
            [attr.aria-describedby]="error() ? 'f-email-e' : null"
          />
          @if (error(); as message) {
            <p class="error" id="f-email-e">{{ message }}</p>
          }
        </div>
        <p class="form-status is-error" role="alert">{{ failure() }}</p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy()">Enviar enlace</button>
          <a routerLink="/entrar">Cancelar</a>
        </div>
      </form>
    }
  `,
  styleUrl: './account-page.css',
})
export class ForgotPassword {
  private readonly auth = inject(AuthService);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly sent = signal(false);
  protected readonly failure = signal('');

  protected error(): string | null {
    const control = this.form.controls.email;
    return fieldError(control, this.submitted() || control.touched);
  }

  protected async submit(): Promise<void> {
    this.submitted.set(true);
    this.failure.set('');
    if (this.form.invalid) return;
    this.busy.set(true);
    try {
      await this.auth.forgotPassword(this.form.controls.email.value);
      this.sent.set(true);
    } catch (error) {
      this.failure.set(problemMessage(problemOf(error), 'No hemos podido enviar el correo.'));
    } finally {
      this.busy.set(false);
    }
  }
}
