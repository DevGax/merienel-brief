import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  input,
  computed,
  inject,
  signal,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';

import { Category } from '../../core/api/category';
import { CategoriesService } from '../../core/api/categories.service';
import { problemMessage, problemOf } from '../../core/api/problem';
import {
  FONT_SCALE,
  Preferences,
  Profile as ProfileModel,
} from '../../core/account/account.models';
import { AccountService } from '../../core/account/account.service';
import { ReadingPreferences } from '../../core/account/reading-preferences';
import { AuthService } from '../../core/auth/auth.service';
import { ThemePreference } from '../../core/theme/theme.service';
import { applyServerErrors, fieldError } from '../../shared/forms/field-error';
import { formatInZone, timeZoneOptions } from '../../shared/forms/time-zones';
import { firstValueFrom } from 'rxjs';
import { TwoFactor } from './two-factor';

type Status = { kind: 'ok' | 'error'; text: string } | null;

@Component({
  selector: 'mb-profile',
  imports: [ReactiveFormsModule, RouterLink, TwoFactor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="kicker">Tu cuenta</p>
    @if (deleted()) {
      <h1>Tu cuenta se ha borrado</h1>
      <p class="deck">Hemos eliminado tu cuenta y todos sus datos. Gracias por leer.</p>
      <p><a routerLink="/">Volver a la portada</a></p>
    } @else if (loadError()) {
      <h1>Tu cuenta</h1>
      <p class="form-status is-error" role="alert">{{ loadError() }}</p>
    } @else if (!profile()) {
      <h1>Tu cuenta</h1>
      <p role="status">Cargando…</p>
    } @else {
      @let p = profile()!;
      <h1>{{ p.displayName || 'Tu cuenta' }}</h1>
      <p class="deck">{{ p.email }}</p>

      <h2 id="datos">Datos</h2>
      <form
        class="form"
        [formGroup]="profileForm"
        (ngSubmit)="saveProfile()"
        aria-labelledby="datos"
        novalidate
      >
        <div class="field">
          <label for="p-name">Nombre</label>
          <input
            id="p-name"
            type="text"
            formControlName="displayName"
            autocomplete="nickname"
            [attr.aria-invalid]="!!profileError('displayName')"
            [attr.aria-describedby]="profileError('displayName') ? 'p-name-e' : null"
          />
          @if (profileError('displayName'); as m) {
            <p class="error" id="p-name-e">{{ m }}</p>
          }
        </div>
        <div class="field">
          <label for="p-tz">Zona horaria</label>
          <select id="p-tz" formControlName="timeZone" aria-describedby="p-tz-h">
            @for (zone of zones(); track zone) {
              <option [value]="zone">{{ zone }}</option>
            }
          </select>
          <p class="hint" id="p-tz-h">
            Tu día de lectura empieza a medianoche en esta zona. Los cambios entran en vigor a la
            medianoche siguiente y solo puedes hacer uno cada 7 días.
            @if (p.pendingTimeZone && p.pendingTimeZoneEffectiveAt) {
              <strong
                >Cambio pendiente: {{ p.pendingTimeZone }} desde el
                {{ when(p.pendingTimeZoneEffectiveAt, p.timeZone) }}.</strong
              >
            } @else if (changeAvailable(); as date) {
              Podrás volver a cambiarla a partir del {{ date }}.
            }
          </p>
        </div>
        <p class="form-status" [class.is-error]="profileStatus()?.kind === 'error'" role="status">
          {{ profileStatus()?.text }}
        </p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy()">Guardar datos</button>
        </div>
      </form>

      <h2 id="lectura">Lectura</h2>
      <form
        class="form"
        [formGroup]="preferencesForm"
        (ngSubmit)="savePreferences()"
        aria-labelledby="lectura"
        novalidate
      >
        <fieldset class="field">
          <legend class="legend">Tema</legend>
          @for (option of themes; track option.value) {
            <label class="choice"
              ><input type="radio" formControlName="theme" [value]="option.value" />
              {{ option.label }}</label
            >
          }
        </fieldset>
        <div class="field">
          <label for="p-scale"
            >Tamaño de letra: {{ preferencesForm.controls.fontScalePercent.value }} %</label
          >
          <input
            id="p-scale"
            type="range"
            formControlName="fontScalePercent"
            [min]="scale.min"
            [max]="scale.max"
            [step]="scale.step"
          />
        </div>
        <label class="choice"
          ><input type="checkbox" formControlName="reducedMotion" /> Reducir animaciones</label
        >
        <fieldset class="field">
          <legend class="legend">Categorías que prefieres</legend>
          <p class="hint">Solo ordenan y filtran tu vista. La edición es la misma para todos.</p>
          @for (category of categories(); track category.id) {
            <label class="choice">
              <input
                type="checkbox"
                [checked]="selected().has(category.id)"
                (change)="toggle(category.id)"
              />
              {{ category.name }}
            </label>
          }
        </fieldset>
        <p
          class="form-status"
          [class.is-error]="preferencesStatus()?.kind === 'error'"
          role="status"
        >
          {{ preferencesStatus()?.text }}
        </p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy()">Guardar preferencias</button>
        </div>
      </form>

      <h2 id="seguridad">Seguridad</h2>
      <form
        class="form"
        [formGroup]="passwordForm"
        (ngSubmit)="changePassword()"
        aria-labelledby="seguridad"
        novalidate
      >
        <div class="field">
          <label for="p-current">Contraseña actual</label>
          <input
            id="p-current"
            type="password"
            formControlName="currentPassword"
            autocomplete="current-password"
            [attr.aria-invalid]="!!passwordError('currentPassword')"
            [attr.aria-describedby]="passwordError('currentPassword') ? 'p-current-e' : null"
          />
          @if (passwordError('currentPassword'); as m) {
            <p class="error" id="p-current-e">{{ m }}</p>
          }
        </div>
        <div class="field">
          <label for="p-new">Contraseña nueva</label>
          <input
            id="p-new"
            type="password"
            formControlName="newPassword"
            autocomplete="new-password"
            [attr.aria-invalid]="!!passwordError('newPassword')"
            [attr.aria-describedby]="passwordError('newPassword') ? 'p-new-h p-new-e' : 'p-new-h'"
          />
          <p class="hint" id="p-new-h">Al menos 12 caracteres. Se cerrarán tus otras sesiones.</p>
          @if (passwordError('newPassword'); as m) {
            <p class="error" id="p-new-e">{{ m }}</p>
          }
        </div>
        <p class="form-status" [class.is-error]="passwordStatus()?.kind === 'error'" role="status">
          {{ passwordStatus()?.text }}
        </p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy()">Cambiar contraseña</button>
          <button class="button secondary" type="button" (click)="logout()" [disabled]="busy()">
            Cerrar sesión
          </button>
        </div>
      </form>

      <h2 id="verificacion">Verificación en dos pasos</h2>
      <mb-two-factor [required]="verificacion() === 'requerida'" />

      <h2 id="tus-datos">Tus datos</h2>
      <p>
        Puedes descargar una copia de tus datos o borrar la cuenta. El borrado es inmediato y no se
        puede deshacer.
      </p>
      <div class="actions">
        <button class="button secondary" type="button" (click)="exportData()" [disabled]="busy()">
          Descargar mis datos
        </button>
      </div>
      <form
        class="form delete"
        [formGroup]="deleteForm"
        (ngSubmit)="deleteAccount()"
        aria-labelledby="borrar"
        novalidate
      >
        <p class="legend" id="borrar">Borrar la cuenta</p>
        <div class="field">
          <label for="p-delete">Escribe tu contraseña para confirmar</label>
          <input
            id="p-delete"
            type="password"
            formControlName="password"
            autocomplete="current-password"
            [attr.aria-invalid]="!!deleteError()"
            [attr.aria-describedby]="deleteError() ? 'p-delete-e' : null"
          />
          @if (deleteError(); as m) {
            <p class="error" id="p-delete-e">{{ m }}</p>
          }
        </div>
        <label class="choice"
          ><input type="checkbox" formControlName="confirm" /> Entiendo que se borrarán todos mis
          datos</label
        >
        <p class="form-status" [class.is-error]="dataStatus()?.kind === 'error'" role="status">
          {{ dataStatus()?.text }}
        </p>
        <div class="actions">
          <button
            class="button danger"
            type="submit"
            [disabled]="busy() || !deleteForm.controls.confirm.value"
          >
            Borrar mi cuenta
          </button>
        </div>
      </form>
    }
  `,
  styleUrl: './account-page.css',
  styles: `
    .delete {
      margin-block-start: var(--sp-6);
      padding: var(--sp-5);
      border: 1px solid var(--c-accent);
    }
  `,
})
export class Profile implements OnInit {
  /** `requerida` cuando la mesa nos manda a activar la verificación en dos pasos (roleGuard). */
  readonly verificacion = input<string>();
  private readonly account = inject(AccountService);
  private readonly auth = inject(AuthService);
  private readonly reading = inject(ReadingPreferences);
  private readonly categoriesApi = inject(CategoriesService);
  private readonly router = inject(Router);
  private readonly fb = inject(NonNullableFormBuilder);

  protected readonly scale = FONT_SCALE;
  protected readonly themes: { value: ThemePreference; label: string }[] = [
    { value: 'system', label: 'Como el sistema' },
    { value: 'light', label: 'Claro' },
    { value: 'dark', label: 'Oscuro' },
  ];

  protected readonly profile = signal<ProfileModel | null>(null);
  protected readonly categories = signal<Category[]>([]);
  protected readonly selected = signal<Set<string>>(new Set());
  protected readonly zones = computed(() =>
    timeZoneOptions(this.profile()?.timeZone ?? 'Europe/Madrid'),
  );
  protected readonly busy = signal(false);
  protected readonly deleted = signal(false);
  protected readonly loadError = signal('');
  protected readonly profileStatus = signal<Status>(null);
  protected readonly preferencesStatus = signal<Status>(null);
  protected readonly passwordStatus = signal<Status>(null);
  protected readonly dataStatus = signal<Status>(null);
  private readonly submitted = signal({ profile: false, password: false, delete: false });

  protected readonly profileForm = this.fb.group({
    displayName: ['', [Validators.maxLength(80)]],
    timeZone: ['', [Validators.required]],
  });
  protected readonly preferencesForm = this.fb.group({
    theme: ['system' as ThemePreference],
    fontScalePercent: [100],
    reducedMotion: [false],
  });
  protected readonly passwordForm = this.fb.group({
    currentPassword: ['', [Validators.required]],
    newPassword: ['', [Validators.required, Validators.minLength(12), Validators.maxLength(128)]],
  });
  protected readonly deleteForm = this.fb.group({
    password: ['', [Validators.required]],
    confirm: [false],
  });

  protected readonly changeAvailable = computed(() => {
    const p = this.profile();
    if (!p?.timeZoneChangeAvailableAt || Date.parse(p.timeZoneChangeAvailableAt) <= Date.now())
      return null;
    return this.when(p.timeZoneChangeAvailableAt, p.timeZone);
  });

  async ngOnInit(): Promise<void> {
    try {
      const [profile, preferences, categories] = await Promise.all([
        this.account.profile(),
        this.account.preferences(),
        firstValueFrom(this.categoriesApi.list()),
      ]);
      this.showProfile(profile);
      this.showPreferences(preferences);
      this.categories.set(categories);
    } catch (error) {
      this.loadError.set(problemMessage(problemOf(error), 'No hemos podido cargar tu cuenta.'));
    }
  }

  protected when(iso: string, timeZone: string): string {
    return formatInZone(iso, timeZone);
  }

  protected profileError(name: 'displayName'): string | null {
    const control = this.profileForm.controls[name];
    return fieldError(control, this.submitted().profile || control.touched);
  }

  protected passwordError(name: 'currentPassword' | 'newPassword'): string | null {
    const control = this.passwordForm.controls[name];
    return fieldError(control, this.submitted().password || control.touched);
  }

  protected deleteError(): string | null {
    const control = this.deleteForm.controls.password;
    return fieldError(control, this.submitted().delete || control.touched);
  }

  protected toggle(id: string): void {
    const next = new Set(this.selected());
    if (!next.delete(id)) next.add(id);
    this.selected.set(next);
  }

  protected async saveProfile(): Promise<void> {
    this.submitted.update((s) => ({ ...s, profile: true }));
    if (this.profileForm.invalid) return;
    const current = this.profile()!;
    const { displayName, timeZone } = this.profileForm.getRawValue();
    await this.run(this.profileStatus, async () => {
      const updated = await this.account.updateProfile({
        displayName: displayName.trim(),
        timeZone: timeZone === current.timeZone && !current.pendingTimeZone ? null : timeZone,
      });
      this.showProfile(updated);
      return 'Datos guardados.';
    });
  }

  protected async savePreferences(): Promise<void> {
    const value = this.preferencesForm.getRawValue();
    await this.run(this.preferencesStatus, async () => {
      const saved = await this.account.updatePreferences({
        theme: value.theme,
        fontScalePercent: Number(value.fontScalePercent),
        reducedMotion: value.reducedMotion,
        preferredCategoryIds: [...this.selected()],
      });
      this.showPreferences(saved);
      this.reading.apply(saved);
      return 'Preferencias guardadas.';
    });
  }

  protected async changePassword(): Promise<void> {
    this.submitted.update((s) => ({ ...s, password: true }));
    if (this.passwordForm.invalid) return;
    const { currentPassword, newPassword } = this.passwordForm.getRawValue();
    await this.run(
      this.passwordStatus,
      async () => {
        await this.auth.changePassword(currentPassword, newPassword);
        this.passwordForm.reset();
        this.submitted.update((s) => ({ ...s, password: false }));
        return 'Contraseña cambiada. Hemos cerrado tus otras sesiones.';
      },
      this.passwordForm.controls,
    );
  }

  protected async logout(): Promise<void> {
    this.busy.set(true);
    await this.auth.logout();
    await this.router.navigateByUrl('/');
  }

  protected async exportData(): Promise<void> {
    await this.run(this.dataStatus, async () => {
      const response = await this.account.exportData();
      const name =
        /filename="?([^";]+)"?/.exec(response.headers.get('Content-Disposition') ?? '')?.[1] ??
        'merienel-brief-datos.json';
      const url = URL.createObjectURL(response.body!);
      const link = document.createElement('a');
      link.href = url;
      link.download = name;
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 0);
      return 'Descarga iniciada.';
    });
  }

  protected async deleteAccount(): Promise<void> {
    this.submitted.update((s) => ({ ...s, delete: true }));
    if (this.deleteForm.invalid || !this.deleteForm.controls.confirm.value) return;
    await this.run(this.dataStatus, async () => {
      await this.account.deleteAccount(this.deleteForm.controls.password.value);
      this.auth.forget();
      this.deleted.set(true);
      return '';
    });
  }

  private showProfile(profile: ProfileModel): void {
    this.profile.set(profile);
    this.profileForm.reset({
      displayName: profile.displayName ?? '',
      timeZone: profile.pendingTimeZone ?? profile.timeZone,
    });
  }

  private showPreferences(preferences: Preferences): void {
    this.preferencesForm.reset({
      theme: preferences.theme,
      fontScalePercent: preferences.fontScalePercent,
      reducedMotion: preferences.reducedMotion,
    });
    this.selected.set(new Set(preferences.preferredCategoryIds));
  }

  private async run(
    status: ReturnType<typeof signal<Status>>,
    work: () => Promise<string>,
    controls?: Record<string, import('@angular/forms').AbstractControl>,
  ): Promise<void> {
    this.busy.set(true);
    status.set(null);
    try {
      const text = await work();
      status.set(text ? { kind: 'ok', text } : null);
    } catch (error) {
      const problem = problemOf(error);
      if (!(controls && applyServerErrors(controls, problem?.errors))) {
        status.set({
          kind: 'error',
          text: problemMessage(problem, 'No hemos podido guardar los cambios.'),
        });
      }
    } finally {
      this.busy.set(false);
    }
  }
}
