import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { problemMessage, problemOf } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { applyServerErrors, fieldError } from '../../shared/forms/field-error';
import { detectTimeZone, timeZoneOptions } from '../../shared/forms/time-zones';

@Component({
  selector: 'mb-register',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="kicker">Cuenta</p>
    <h1>Crea tu cuenta</h1>
    @if (sentTo(); as email) {
      <p class="form-status" role="status">
        Te hemos enviado un correo a <strong>{{ email }}</strong> con un enlace para confirmar la
        cuenta. Caduca en 24 horas.
      </p>
      <p class="aside">
        ¿No llega? Revisa la carpeta de correo no deseado o
        <a routerLink="/entrar">vuelve a pedirlo desde la página de acceso</a>.
      </p>
    } @else {
      <p class="deck">
        Diez minutos al día, la misma edición para todos. Solo necesitas un correo.
      </p>
      <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="field">
          <label for="r-email">Correo electrónico</label>
          <input
            id="r-email"
            type="email"
            formControlName="email"
            autocomplete="email"
            [attr.aria-invalid]="!!error('email')"
            [attr.aria-describedby]="error('email') ? 'r-email-e' : null"
          />
          @if (error('email'); as message) {
            <p class="error" id="r-email-e">{{ message }}</p>
          }
        </div>
        <div class="field">
          <label for="r-name">Nombre <span class="hint">(opcional)</span></label>
          <input
            id="r-name"
            type="text"
            formControlName="displayName"
            autocomplete="nickname"
            [attr.aria-invalid]="!!error('displayName')"
            [attr.aria-describedby]="error('displayName') ? 'r-name-e' : null"
          />
          @if (error('displayName'); as message) {
            <p class="error" id="r-name-e">{{ message }}</p>
          }
        </div>
        <div class="field">
          <label for="r-password">Contraseña</label>
          <input
            id="r-password"
            [type]="showPassword() ? 'text' : 'password'"
            formControlName="password"
            autocomplete="new-password"
            [attr.aria-invalid]="!!error('password')"
            [attr.aria-describedby]="
              error('password') ? 'r-password-h r-password-e' : 'r-password-h'
            "
          />
          <p class="hint" id="r-password-h">
            Al menos 12 caracteres. Una frase que recuerdes es más segura que una palabra con
            símbolos.
          </p>
          @if (error('password'); as message) {
            <p class="error" id="r-password-e">{{ message }}</p>
          }
          <label class="choice"
            ><input type="checkbox" (change)="showPassword.set(!showPassword())" /> Mostrar
            contraseña</label
          >
        </div>
        <div class="field">
          <label for="r-tz">Zona horaria</label>
          <select
            id="r-tz"
            formControlName="timeZone"
            aria-describedby="r-tz-h"
            [attr.aria-invalid]="!!error('timeZone')"
          >
            @for (zone of zones; track zone) {
              <option [value]="zone">{{ zone }}</option>
            }
          </select>
          <p class="hint" id="r-tz-h">
            Tu día de lectura empieza a medianoche en esta zona. La hemos detectado de tu navegador.
          </p>
          @if (error('timeZone'); as message) {
            <p class="error">{{ message }}</p>
          }
        </div>
        <p class="hint">
          Al crear la cuenta aceptas los <a routerLink="/terminos">términos de uso</a> y la
          <a routerLink="/privacidad">política de privacidad</a>.
        </p>
        <p class="form-status is-error" role="alert">{{ failure() }}</p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy()">Crear cuenta</button>
          <a routerLink="/entrar">Ya tengo cuenta</a>
        </div>
      </form>
    }
  `,
  styleUrl: './account-page.css',
})
export class Register {
  private readonly auth = inject(AuthService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly detected = detectTimeZone();

  protected readonly zones = timeZoneOptions(this.detected);
  protected readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    displayName: ['', [Validators.maxLength(80)]],
    password: ['', [Validators.required, Validators.minLength(12), Validators.maxLength(128)]],
    timeZone: [this.detected, [Validators.required]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly failure = signal('');
  protected readonly showPassword = signal(false);
  protected readonly sentTo = signal<string | null>(null);

  protected error(name: keyof typeof this.form.controls): string | null {
    const control = this.form.controls[name];
    return fieldError(control, this.submitted() || control.touched);
  }

  protected async submit(): Promise<void> {
    this.submitted.set(true);
    this.failure.set('');
    if (this.form.invalid) return;
    this.busy.set(true);
    const value = this.form.getRawValue();
    try {
      await this.auth.register({ ...value, displayName: value.displayName.trim() || null });
      this.sentTo.set(value.email);
    } catch (error) {
      const problem = problemOf(error);
      if (!applyServerErrors(this.form.controls, problem?.errors)) {
        this.failure.set(problemMessage(problem, 'No hemos podido crear la cuenta.'));
      }
    } finally {
      this.busy.set(false);
    }
  }
}
