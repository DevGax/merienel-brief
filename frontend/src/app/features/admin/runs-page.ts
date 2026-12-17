import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';

import { problemMessage, problemOf } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { AdminApi } from './admin-api';
import { JobRun, dateTime } from './admin.models';

const JOBS = [
  '',
  'ingest',
  'cluster',
  'triage',
  'generate',
  'evaluate',
  'prepare-edition',
  'publish-edition',
  'cleanup',
];

/**
 * Ejecuciones de los jobs: estado, volumen y el resumen de error o fallback de cada una. Un Admin
 * puede encolar una ejecución manual del job filtrado (la hace un Worker; queda auditada).
 */
@Component({
  selector: 'mb-admin-runs',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Ejecuciones</h1>
    <div class="toolbar">
      <div class="field">
        <label for="job-filter">Job</label>
        <select id="job-filter" (change)="filter($any($event.target).value)">
          @for (j of jobs; track j) {
            <option [value]="j" [selected]="j === (job() ?? '')">{{ j || 'Todos' }}</option>
          }
        </select>
      </div>
      <button type="button" class="button secondary small" (click)="load(false)">Actualizar</button>
      @if (isAdmin()) {
        <button
          type="button"
          class="button small"
          [disabled]="!job() || triggering()"
          [attr.aria-describedby]="job() ? null : 'trigger-hint'"
          (click)="trigger()"
        >
          Ejecutar ahora
        </button>
        @if (!job()) {
          <p id="trigger-hint" class="hint">Elige un job para ejecutarlo a mano.</p>
        }
      }
    </div>
    <p class="form-status" [class.is-error]="isError()" role="status" data-testid="trigger-message">
      {{ message() }}
    </p>
    @if (failed()) {
      <p role="alert">No se han podido cargar las ejecuciones.</p>
    } @else {
      <div class="table-scroll" role="region" aria-label="Tabla de ejecuciones" tabindex="0">
        <table class="desk-table">
          <thead>
            <tr>
              <th scope="col">Inicio</th>
              <th scope="col">Job</th>
              <th scope="col">Origen</th>
              <th scope="col">Estado</th>
              <th scope="col" class="num">Entrada</th>
              <th scope="col" class="num">Salida</th>
              <th scope="col">Resumen</th>
            </tr>
          </thead>
          <tbody>
            @for (r of items(); track r.id) {
              <tr>
                <td>{{ when(r.startedAt) }}</td>
                <td>{{ r.kind }}</td>
                <td>{{ r.trigger }}</td>
                <td>
                  <span
                    class="pill"
                    [class.is-good]="r.status === 'succeeded'"
                    [class.is-warn]="r.status === 'skipped' || r.status === 'partiallySucceeded'"
                    [class.is-bad]="r.status === 'failed'"
                    >{{ r.status }}</span
                  >
                </td>
                <td class="num">{{ r.itemsIn }}</td>
                <td class="num">{{ r.itemsOut }}</td>
                <td>{{ r.errorSummary || '—' }}</td>
              </tr>
            } @empty {
              <tr>
                <td colspan="7">Sin ejecuciones.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
      @if (nextCursor()) {
        <p class="more">
          <button type="button" class="button secondary small" (click)="load(true)">
            Cargar más
          </button>
        </p>
      }
    }
  `,
})
export class RunsPage {
  private readonly api = inject(AdminApi);
  private readonly auth = inject(AuthService);
  protected readonly jobs = JOBS;
  protected readonly isAdmin = computed(() => this.auth.user()?.roles.includes('Admin') ?? false);
  protected readonly job = signal<string | null>(null);
  protected readonly triggering = signal(false);
  protected readonly message = signal('');
  protected readonly isError = signal(false);
  protected readonly when = dateTime;
  protected readonly items = signal<JobRun[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly failed = signal(false);

  constructor() {
    void this.load(false);
  }

  protected filter(job: string): void {
    this.job.set(job || null);
    this.message.set('');
    void this.load(false);
  }

  protected async trigger(): Promise<void> {
    const job = this.job();
    if (!job) return;
    this.triggering.set(true);
    try {
      const result = await this.api.triggerJob(job, crypto.randomUUID());
      this.isError.set(false);
      this.message.set(
        result.accepted
          ? `Ejecución de ${job} encolada: la hará un Worker en unos segundos. Pulsa «Actualizar» para verla.`
          : `Esa ejecución de ${job} ya estaba encolada.`,
      );
    } catch (error) {
      this.isError.set(true);
      this.message.set(problemMessage(problemOf(error), `No se ha podido encolar ${job}.`));
    } finally {
      this.triggering.set(false);
    }
  }

  protected async load(more: boolean): Promise<void> {
    try {
      const page = await this.api.runs(this.job(), more ? this.nextCursor() : null);
      this.items.set(more ? [...this.items(), ...page.items] : page.items);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    }
  }
}
