import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { DomSanitizer, SafeUrl } from '@angular/platform-browser';

import { problemMessage, problemOf } from '../../core/api/problem';
import { MfaSetup, MfaStatus } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { MfaService } from './mfa.service';

type Status = { kind: 'ok' | 'error'; text: string } | null;

/**
 * Verificación en dos pasos de la propia cuenta (M10, ADR-035): configurarla con una app de autenticación
 * (TOTP), guardar los códigos de recuperación, renovarlos o desactivarla. Obligatoria para la mesa.
 */
@Component({
  selector: 'mb-two-factor',
  imports: [ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (required()) {
      <p class="notice" role="alert">
        Para entrar en la mesa de redacción necesitas la verificación en dos pasos. Actívala aquí;
        después podrás volver a la mesa.
      </p>
    }
    @if (!status()) {
      <p role="status">{{ loadError() || 'Cargando…' }}</p>
    } @else if (recoveryCodes(); as codes) {
      <p>
        <strong>Guarda estos códigos de recuperación</strong> en un lugar seguro (un gestor de
        contraseñas o en papel). Cada uno sirve una sola vez si pierdes el móvil. No volverás a
        verlos.
      </p>
      <ul class="codes" aria-label="Códigos de recuperación">
        @for (c of codes; track c) {
          <li>
            <code>{{ c }}</code>
          </li>
        }
      </ul>
      <div class="actions">
        <button class="button secondary" type="button" (click)="download(codes)">
          Descargar los códigos
        </button>
        <button class="button" type="button" (click)="recoveryCodes.set(null)">
          Ya los he guardado
        </button>
      </div>
    } @else if (status()!.enabled) {
      @let s = status()!;
      <p>
        <strong>Activada.</strong>
        Al entrar te pediremos un código de tu app de autenticación. Te quedan
        {{ s.recoveryCodesLeft }} códigos de recuperación.
      </p>
      @if (!auth.mfaVerified()) {
        <p class="notice">
          Esta sesión empezó sin el código. Cierra sesión y vuelve a entrar para usar la mesa.
        </p>
      }
      <form class="form" [formGroup]="regenerateForm" (ngSubmit)="regenerate()" novalidate>
        <div class="field">
          <label for="mfa-regen">Código de la app para crear códigos de recuperación nuevos</label>
          <input
            id="mfa-regen"
            type="text"
            inputmode="numeric"
            autocomplete="one-time-code"
            maxlength="6"
            formControlName="code"
            aria-describedby="mfa-regen-h"
          />
          <p class="hint" id="mfa-regen-h">Los códigos anteriores dejarán de valer.</p>
        </div>
        <div class="actions">
          <button class="button secondary" type="submit" [disabled]="busy()">
            Crear códigos nuevos
          </button>
        </div>
      </form>
      <form class="form" [formGroup]="disableForm" (ngSubmit)="disable()" novalidate>
        <p class="legend">Desactivar la verificación en dos pasos</p>
        @if (s.required) {
          <p class="hint">Tu rol la exige: sin ella no podrás usar la mesa de redacción.</p>
        }
        <div class="field">
          <label for="mfa-off-password">Contraseña</label>
          <input
            id="mfa-off-password"
            type="password"
            autocomplete="current-password"
            formControlName="password"
          />
        </div>
        <div class="field">
          <label for="mfa-off-code">Código de la app o de recuperación</label>
          <input
            id="mfa-off-code"
            type="text"
            autocomplete="one-time-code"
            maxlength="32"
            formControlName="code"
          />
        </div>
        <div class="actions">
          <button class="button danger" type="submit" [disabled]="busy()">Desactivar</button>
        </div>
      </form>
    } @else if (setup(); as pending) {
      <ol class="steps">
        <li>
          Abre tu app de autenticación (por ejemplo, la de tu gestor de contraseñas) y añade una
          cuenta con esta clave:
          <p class="key">
            <code>{{ pending.sharedKey }}</code>
          </p>
          @if (setupLink(); as link) {
            <p class="hint">
              En el móvil puedes <a [href]="link">abrirla directamente en la app</a>.
            </p>
          }
        </li>
        <li>
          <form class="form" [formGroup]="enableForm" (ngSubmit)="enable()" novalidate>
            <div class="field">
              <label for="mfa-enable">Escribe el código de 6 dígitos que muestra la app</label>
              <input
                id="mfa-enable"
                type="text"
                inputmode="numeric"
                autocomplete="one-time-code"
                maxlength="6"
                formControlName="code"
              />
            </div>
            <div class="actions">
              <button class="button" type="submit" [disabled]="busy()">Activar</button>
              <button
                class="button secondary"
                type="button"
                (click)="setup.set(null)"
                [disabled]="busy()"
              >
                Cancelar
              </button>
            </div>
          </form>
        </li>
      </ol>
    } @else {
      <p>
        Además de la contraseña, te pediremos un código que cambia cada 30 segundos en tu móvil.
        @if (status()!.required) {
          Tu rol en la mesa de redacción la exige.
        } @else {
          Es opcional para lectores.
        }
      </p>
      <div class="actions">
        <button class="button" type="button" (click)="start()" [disabled]="busy()">
          Configurar la verificación en dos pasos
        </button>
      </div>
    }
    <p class="form-status" [class.is-error]="message()?.kind === 'error'" role="status">
      {{ message()?.text }}
    </p>
  `,
  styles: `
    :host {
      display: block;
    }
    .notice {
      border-inline-start: 3px solid var(--c-accent);
      padding-inline-start: var(--sp-3);
    }
    .codes {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(9rem, 1fr));
      gap: var(--sp-2);
      padding: 0;
      list-style: none;
    }
    .key code,
    .codes code {
      font-size: 1.05em;
      letter-spacing: 0.05em;
      user-select: all;
    }
    .steps {
      display: grid;
      gap: var(--sp-4);
      padding-inline-start: 1.25rem;
    }
  `,
})
export class TwoFactor implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly mfa = inject(MfaService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly fb = inject(NonNullableFormBuilder);

  /** Se llegó aquí porque la mesa la exige (query param `verificacion=requerida`). */
  readonly required = input(false);

  protected readonly status = signal<MfaStatus | null>(null);
  protected readonly loadError = signal('');
  protected readonly setup = signal<MfaSetup | null>(null);
  protected readonly setupLink = signal<SafeUrl | null>(null);
  protected readonly recoveryCodes = signal<string[] | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<Status>(null);

  protected readonly enableForm = this.fb.group({ code: ['', Validators.required] });
  protected readonly regenerateForm = this.fb.group({ code: ['', Validators.required] });
  protected readonly disableForm = this.fb.group({
    password: ['', Validators.required],
    code: ['', Validators.required],
  });

  ngOnInit(): void {
    void this.reload();
  }

  protected start(): Promise<void> {
    return this.run(async () => {
      const setup = await this.mfa.setup();
      this.setup.set(setup);
      // Solo el esquema otpauth://totp/ que genera el servidor; Angular lo bloquearía por desconocido.
      this.setupLink.set(
        setup.authenticatorUri.startsWith('otpauth://totp/')
          ? this.sanitizer.bypassSecurityTrustUrl(setup.authenticatorUri)
          : null,
      );
      this.enableForm.reset();
      return null;
    });
  }

  protected enable(): Promise<void> {
    if (this.enableForm.invalid) return this.fail('Escribe el código de la app.');
    return this.run(async () => {
      const codes = await this.mfa.enable(this.enableForm.getRawValue().code.trim());
      this.setup.set(null);
      this.recoveryCodes.set(codes);
      await this.reload();
      return 'Verificación en dos pasos activada.';
    });
  }

  protected regenerate(): Promise<void> {
    if (this.regenerateForm.invalid) return this.fail('Escribe el código de la app.');
    return this.run(async () => {
      const codes = await this.mfa.regenerateRecoveryCodes(
        this.regenerateForm.getRawValue().code.trim(),
      );
      this.regenerateForm.reset();
      this.recoveryCodes.set(codes);
      await this.reload();
      return 'Códigos de recuperación renovados. Los anteriores ya no valen.';
    });
  }

  protected disable(): Promise<void> {
    if (this.disableForm.invalid) return this.fail('Escribe la contraseña y un código.');
    return this.run(async () => {
      const { password, code } = this.disableForm.getRawValue();
      await this.mfa.disable(password, code.trim());
      this.disableForm.reset();
      await this.reload();
      return 'Verificación en dos pasos desactivada.';
    });
  }

  protected download(codes: string[]): void {
    const text = `MERIENEL BRIEF · códigos de recuperación\nCada código sirve una sola vez.\n\n${codes.join('\n')}\n`;
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain;charset=utf-8' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = 'merienel-brief-codigos-de-recuperacion.txt';
    link.click();
    URL.revokeObjectURL(url);
  }

  private async reload(): Promise<void> {
    try {
      this.status.set(await this.mfa.status());
    } catch (error) {
      this.loadError.set(problemMessage(problemOf(error), 'No se ha podido cargar el estado.'));
    }
  }

  private fail(text: string): Promise<void> {
    this.message.set({ kind: 'error', text });
    return Promise.resolve();
  }

  private async run(action: () => Promise<string | null>): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      const done = await action();
      if (done) this.message.set({ kind: 'ok', text: done });
    } catch (error) {
      this.message.set({
        kind: 'error',
        text: problemMessage(problemOf(error), 'No se ha podido completar la acción.'),
      });
    } finally {
      this.busy.set(false);
    }
  }
}
