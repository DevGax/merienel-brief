import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';

import { AdminApi } from './admin-api';
import { AdminSourceEntry, dateTime } from './admin.models';

/**
 * Fuentes (consulta): licencia, modo de uso y salud de cada conector. El alta, la verificación de
 * licencia y la habilitación siguen en la API de M5 (docs/API.md), con su auditoría.
 */
@Component({
  selector: 'mb-admin-sources',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Fuentes</h1>
    @if (failed()) {
      <p role="alert">No se han podido cargar las fuentes.</p>
    } @else {
      <div class="table-scroll" role="region" aria-label="Tabla de fuentes" tabindex="0">
        <table class="desk-table">
          <thead>
            <tr>
              <th scope="col">Fuente</th>
              <th scope="col">Conector</th>
              <th scope="col">Licencia</th>
              <th scope="col">Uso</th>
              <th scope="col">Estado</th>
              <th scope="col">Última lectura correcta</th>
              <th scope="col" class="num">Fallos seguidos</th>
            </tr>
          </thead>
          <tbody>
            @for (s of items(); track s.id) {
              <tr>
                <td>
                  <a [href]="s.homepageUrl" target="_blank" rel="noopener noreferrer">{{
                    s.name
                  }}</a>
                </td>
                <td>{{ s.connector }}</td>
                <td>
                  {{ s.licenseType }}
                  @if (!s.licenseVerifiedAt) {
                    <span class="pill is-warn">Sin verificar</span>
                  }
                </td>
                <td>{{ s.usageMode }}</td>
                <td>
                  @if (s.isEnabled) {
                    <span class="pill is-good">Habilitada</span>
                  } @else {
                    <span class="pill">Deshabilitada</span>
                    <span class="meta">{{ s.disabledReason }}</span>
                  }
                </td>
                <td>{{ when(s.lastSucceededAt) }}</td>
                <td class="num">
                  {{ s.consecutiveFailures }}
                  @if (s.lastError) {
                    <span class="meta" [title]="s.lastError">⚠</span>
                  }
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="7">No hay fuentes dadas de alta.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    }
  `,
})
export class SourcesPage {
  private readonly api = inject(AdminApi);
  protected readonly when = dateTime;
  protected readonly items = signal<AdminSourceEntry[]>([]);
  protected readonly failed = signal(false);

  constructor() {
    this.api.sources().then(
      (s) => this.items.set(s),
      () => this.failed.set(true),
    );
  }
}
