import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';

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

/** Ejecuciones de los jobs: estado, volumen y el resumen de error o fallback de cada una. */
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
            <option [value]="j">{{ j || 'Todos' }}</option>
          }
        </select>
      </div>
    </div>
    @if (failed()) {
      <p role="alert">No se han podido cargar las ejecuciones.</p>
    } @else {
      <div class="table-scroll">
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
  protected readonly jobs = JOBS;
  protected readonly when = dateTime;
  protected readonly items = signal<JobRun[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly failed = signal(false);
  private job: string | null = null;

  constructor() {
    void this.load(false);
  }

  protected filter(job: string): void {
    this.job = job || null;
    void this.load(false);
  }

  protected async load(more: boolean): Promise<void> {
    try {
      const page = await this.api.runs(this.job, more ? this.nextCursor() : null);
      this.items.set(more ? [...this.items(), ...page.items] : page.items);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    }
  }
}
