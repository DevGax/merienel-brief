import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { problemMessage, problemOf } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { applyServerErrors, fieldError } from '../../shared/forms/field-error';

@Component({
  selector: 'mb-reset-password',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="kicker">Cuenta</p>
    <h1>Elige una contraseña nueva</h1>
    @if (done()) {
      <p class="form-status" role="status">
        Contraseña cambiada. Por seguridad hemos cerrado todas tus sesiones abiertas.
      </p>
      <p><a class="button" routerLink="/entrar">Entrar</a></p>
    } @else if (!u() || !t()) {
      <p class="deck">
        Este enlace está incompleto. <a routerLink="/recuperar-contrasena">Pide uno nuevo</a>.
      </p>
    } @else {
      <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="field">
          <label for="p-password">Contraseña nueva</label>
          <input
            id="p-password"
            [type]="showPassword() ? 'text' : 'password'"
            formControlName="newPassword"
            autocomplete="new-password"
            [attr.aria-invalid]="!!error()"
            [attr.aria-describedby]="error() ? 'p-password-h p-password-e' : 'p-password-h'"
          />
          <p class="hint" id="p-password-h">Al menos 12 caracteres.</p>
          @if (error(); as message) {
            <p class="error" id="p-password-e">{{ message }}</p>
          }
          <label class="choice"
            ><input type="checkbox" (change)="showPassword.set(!showPassword())" /> Mostrar
            contraseña</label
          >
        </div>
        <p class="form-status is-error" role="alert">{{ failure() }}</p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy()">Guardar contraseña</button>
        </div>
      </form>
    }
  `,
  styleUrl: './account-page.css',
})
export class ResetPassword {
  private readonly auth = inject(AuthService);

  readonly u = input<string>();
  readonly t = input<string>();

  protected readonly form = inject(NonNullableFormBuilder).group({
    newPassword: ['', [Validators.required, Validators.minLength(12), Validators.maxLength(128)]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly done = signal(false);
  protected readonly failure = signal('');
  protected readonly showPassword = signal(false);

  protected error(): string | null {
    const control = this.form.controls.newPassword;
    return fieldError(control, this.submitted() || control.touched);
  }

  protected async submit(): Promise<void> {
    this.submitted.set(true);
    this.failure.set('');
    if (this.form.invalid) return;
    this.busy.set(true);
    try {
      await this.auth.resetPassword(this.u()!, this.t()!, this.form.controls.newPassword.value);
      this.auth.forget();
      this.done.set(true);
    } catch (error) {
      const problem = problemOf(error);
      if (!applyServerErrors(this.form.controls, problem?.errors)) {
        this.failure.set(
          problem?.errors?.['token']?.[0] ??
            problemMessage(problem, 'El enlace no es válido o ha caducado.'),
        );
      }
    } finally {
      this.busy.set(false);
    }
  }
}
