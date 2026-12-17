import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';

import { AdminApi } from './admin-api';
import { AuditEntry, dateTime } from './admin.models';

const TYPES = ['', 'article', 'edition', 'editorial_settings', 'user', 'content_source', 'job'];

/** Registro de auditoría: quién hizo qué, cuándo y con qué antes y después. Solo lectura. */
@Component({
  selector: 'mb-admin-audit',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Auditoría</h1>
    <div class="toolbar">
      <div class="field">
        <label for="entity-filter">Entidad</label>
        <select id="entity-filter" (change)="filter($any($event.target).value)">
          @for (t of types; track t) {
            <option [value]="t">{{ t || 'Todas' }}</option>
          }
        </select>
      </div>
    </div>
    @if (failed()) {
      <p role="alert">No se ha podido cargar la auditoría.</p>
    } @else {
      <div class="table-scroll" role="region" aria-label="Tabla de auditoría" tabindex="0">
        <table class="desk-table">
          <thead>
            <tr>
              <th scope="col">Cuándo</th>
              <th scope="col">Rol</th>
              <th scope="col">Acción</th>
              <th scope="col">Entidad</th>
              <th scope="col">Cambio</th>
            </tr>
          </thead>
          <tbody>
            @for (e of items(); track e.id) {
              <tr>
                <td>{{ when(e.occurredAt) }}</td>
                <td>{{ e.actorRole }}</td>
                <td>{{ e.action }}</td>
                <td>
                  {{ e.entityType }} <span class="meta">{{ e.entityId }}</span>
                </td>
                <td>
                  @if (e.before || e.after) {
                    <details>
                      <summary>Ver</summary>
                      @if (e.before) {
                        <p class="meta">Antes</p>
                        <pre>{{ e.before }}</pre>
                      }
                      @if (e.after) {
                        <p class="meta">Después</p>
                        <pre>{{ e.after }}</pre>
                      }
                    </details>
                  } @else {
                    —
                  }
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="5">Sin registros.</td>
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
export class AuditPage {
  private readonly api = inject(AdminApi);
  protected readonly types = TYPES;
  protected readonly when = dateTime;
  protected readonly items = signal<AuditEntry[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly failed = signal(false);
  private entityType: string | null = null;

  constructor() {
    void this.load(false);
  }

  protected filter(type: string): void {
    this.entityType = type || null;
    void this.load(false);
  }

  protected async load(more: boolean): Promise<void> {
    try {
      const page = await this.api.auditLogs(this.entityType, more ? this.nextCursor() : null);
      this.items.set(more ? [...this.items(), ...page.items] : page.items);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    }
  }
}
