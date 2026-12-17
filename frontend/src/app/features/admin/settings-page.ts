import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';

import { problemCode, problemMessage, problemOf } from '../../core/api/problem';
import { AdminApi } from './admin-api';
import { AdminSettings, EditorialSettingsValues, dateTime } from './admin.models';

/**
 * Ajustes editoriales en caliente. Cada guardado lleva la versión leída: si otro Admin guardó entre
 * medias, el servidor responde 409 y aquí se ofrece recargar. Todo cambio queda auditado.
 */
@Component({
  selector: 'mb-admin-settings',
  imports: [ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Ajustes</h1>
    @if (current(); as s) {
      <p class="meta">
        Versión {{ s.version
        }}{{
          s.updatedAt ? ' · guardada el ' + when(s.updatedAt) : ' · valores de la configuración'
        }}
      </p>
      <p class="form-status" [class.is-error]="isError()" role="status">
        {{ message() }}
        @if (conflict()) {
          <button type="button" class="link-button" (click)="load()">Recargar</button>
        }
      </p>
      <form class="form" [formGroup]="form" (ngSubmit)="save(s)">
        <fieldset formGroupName="composition">
          <legend>Composición de la edición</legend>
          <div class="grid">
            <div class="field">
              <label for="minPieces">Piezas para edición completa</label
              ><input id="minPieces" type="number" formControlName="minPieces" />
            </div>
            <div class="field">
              <label for="minReducedPieces">Mínimo para edición reducida</label
              ><input id="minReducedPieces" type="number" formControlName="minReducedPieces" />
            </div>
            <div class="field">
              <label for="maxPieces">Máximo de piezas</label
              ><input id="maxPieces" type="number" formControlName="maxPieces" />
            </div>
            <div class="field">
              <label for="maxPerCategory">Máximo por sección</label
              ><input id="maxPerCategory" type="number" formControlName="maxPerCategory" />
            </div>
            <div class="field">
              <label for="maxNews">Máximo de actualidad</label
              ><input id="maxNews" type="number" formControlName="maxNews" />
            </div>
            <div class="field">
              <label for="maxBriefs">Máximo de datos breves</label
              ><input id="maxBriefs" type="number" formControlName="maxBriefs" />
            </div>
            <div class="field">
              <label for="maxTotalSeconds">Lectura total máxima (s)</label
              ><input id="maxTotalSeconds" type="number" formControlName="maxTotalSeconds" />
            </div>
            <div class="field">
              <label for="newsMaxAgeHours">Caducidad de la actualidad (h)</label
              ><input id="newsMaxAgeHours" type="number" formControlName="newsMaxAgeHours" />
            </div>
          </div>
        </fieldset>
        <fieldset formGroupName="quality">
          <legend>Calidad</legend>
          <div class="grid">
            <div class="field">
              <label for="approveThreshold">Umbral para aprobar (0–1)</label
              ><input
                id="approveThreshold"
                type="number"
                step="0.01"
                formControlName="approveThreshold"
              />
            </div>
            <div class="field">
              <label for="rejectThreshold">Umbral para rechazar (0–1)</label
              ><input
                id="rejectThreshold"
                type="number"
                step="0.01"
                formControlName="rejectThreshold"
              />
            </div>
          </div>
          <label class="choice"
            ><input type="checkbox" formControlName="autoApprove" /> Aprobar automáticamente lo que
            supere el umbral</label
          >
        </fieldset>
        <fieldset formGroupName="budget">
          <legend>Presupuesto de IA</legend>
          <div class="grid">
            <div class="field">
              <label for="dailyUsd">Diario (USD)</label
              ><input id="dailyUsd" type="number" step="0.01" formControlName="dailyUsd" />
            </div>
            <div class="field">
              <label for="monthlyUsd">Mensual (USD)</label
              ><input id="monthlyUsd" type="number" step="0.01" formControlName="monthlyUsd" />
            </div>
            <div class="field">
              <label for="maxArticlesPerDay">Artículos generados al día</label
              ><input id="maxArticlesPerDay" type="number" formControlName="maxArticlesPerDay" />
            </div>
          </div>
        </fieldset>
        <fieldset formGroupName="generation">
          <legend>Generación por ejecución</legend>
          <div class="grid">
            <div class="field">
              <label for="newsPerRun">Historias de actualidad</label
              ><input id="newsPerRun" type="number" formControlName="newsPerRun" />
            </div>
            <div class="field">
              <label for="ephemeridesPerRun">Efemérides</label
              ><input id="ephemeridesPerRun" type="number" formControlName="ephemeridesPerRun" />
            </div>
            <div class="field">
              <label for="evergreenPerRun">Temas atemporales</label
              ><input id="evergreenPerRun" type="number" formControlName="evergreenPerRun" />
            </div>
            <div class="field">
              <label for="minRelevance">Relevancia mínima (0–1)</label
              ><input id="minRelevance" type="number" step="0.01" formControlName="minRelevance" />
            </div>
          </div>
        </fieldset>
        <fieldset formGroupName="archive">
          <legend>Archivo</legend>
          <div class="field">
            <label for="readingPolicy">Lectura del archivo</label>
            <select
              id="readingPolicy"
              formControlName="readingPolicy"
              aria-describedby="policy-hint"
            >
              <option value="sharedDailyBudget">Comparte los diez minutos del día</option>
              <option value="unlimited">Sin límite de tiempo</option>
            </select>
            <p id="policy-hint" class="hint">
              Con el tiempo compartido, leer una edición pasada descuenta del mismo presupuesto que
              la de hoy. Sin límite, el archivo no abre sesión de lectura.
            </p>
          </div>
        </fieldset>
        <div class="actions">
          <button
            type="submit"
            class="button small"
            [disabled]="busy() || form.invalid || form.pristine"
          >
            Guardar ajustes
          </button>
          <button type="button" class="button secondary small" (click)="restoreDefaults(s)">
            Valores por defecto
          </button>
        </div>
      </form>
    } @else if (failed()) {
      <p role="alert">No se han podido cargar los ajustes.</p>
    } @else {
      <p role="status">Cargando…</p>
    }
  `,
  styles: `
    fieldset {
      margin: 0 0 var(--sp-5);
      padding: var(--sp-4);
      border: var(--rule-thin);
    }
    legend {
      padding-inline: var(--sp-2);
      font-weight: 650;
    }
    .grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(14rem, 1fr));
      gap: var(--sp-3) var(--sp-5);
    }
  `,
})
export class SettingsPage {
  private readonly api = inject(AdminApi);
  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly when = dateTime;
  protected readonly current = signal<AdminSettings | null>(null);
  protected readonly failed = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly isError = signal(false);
  protected readonly conflict = signal(false);

  private readonly int = (min: number, max: number) => [
    0,
    [Validators.required, Validators.min(min), Validators.max(max)],
  ];
  private readonly ratio = () => [0, [Validators.required, Validators.min(0), Validators.max(1)]];

  protected readonly form = this.fb.group({
    composition: this.fb.group({
      minPieces: this.int(1, 10),
      minReducedPieces: this.int(1, 10),
      maxPieces: this.int(1, 10),
      maxPerCategory: this.int(1, 10),
      maxNews: this.int(0, 10),
      maxBriefs: this.int(0, 10),
      maxTotalSeconds: this.int(120, 1800),
      newsMaxAgeHours: this.int(6, 168),
    }),
    quality: this.fb.group({
      approveThreshold: this.ratio(),
      rejectThreshold: this.ratio(),
      autoApprove: [false],
    }),
    budget: this.fb.group({
      dailyUsd: [0, [Validators.required, Validators.min(0)]],
      monthlyUsd: [0, [Validators.required, Validators.min(0)]],
      maxArticlesPerDay: this.int(0, 200),
    }),
    generation: this.fb.group({
      newsPerRun: this.int(0, 50),
      ephemeridesPerRun: this.int(0, 50),
      evergreenPerRun: this.int(0, 50),
      minRelevance: this.ratio(),
    }),
    archive: this.fb.group({
      readingPolicy: this.fb.control<'sharedDailyBudget' | 'unlimited'>(
        'sharedDailyBudget',
        Validators.required,
      ),
    }),
  });

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    try {
      const settings = await this.api.settings();
      this.current.set(settings);
      this.form.reset(settings.values);
      this.conflict.set(false);
      this.message.set('');
    } catch {
      this.failed.set(true);
    }
  }

  protected restoreDefaults(s: AdminSettings): void {
    this.form.setValue(s.defaults);
    this.form.markAsDirty();
  }

  protected async save(s: AdminSettings): Promise<void> {
    this.busy.set(true);
    try {
      const saved = await this.api.saveSettings(
        this.form.getRawValue() as EditorialSettingsValues,
        s.version,
      );
      this.current.set(saved);
      this.form.reset(saved.values);
      this.isError.set(false);
      this.conflict.set(false);
      this.message.set(`Ajustes guardados (versión ${saved.version}).`);
    } catch (error) {
      const problem = problemOf(error);
      this.isError.set(true);
      this.conflict.set(problemCode(problem) === 'settings-version-conflict');
      this.message.set(problemMessage(problem, 'No se han podido guardar los ajustes.'));
    } finally {
      this.busy.set(false);
    }
  }
}
