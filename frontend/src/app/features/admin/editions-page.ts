import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { AdminApi } from './admin-api';
import {
  AdminEditionListItem,
  EDITION_KIND_LABELS,
  EDITION_STATUS_LABELS,
  addDays,
  dateTime,
  duration,
  longDate,
} from './admin.models';

/** Ediciones: hoy y mañana a mano, y el archivo de ediciones con su estado. */
@Component({
  selector: 'mb-admin-editions',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Ediciones</h1>
    @if (today(); as t) {
      <p class="actions">
        <a class="button small" [routerLink]="['/admin/ediciones', t]">Edición de hoy</a>
        <a class="button secondary small" [routerLink]="['/admin/ediciones', tomorrow(t)]"
          >Edición de mañana</a
        >
      </p>
    }
    @if (failed()) {
      <p role="alert">No se han podido cargar las ediciones.</p>
    } @else {
      <div class="table-scroll" role="region" aria-label="Tabla de ediciones" tabindex="0">
        <table class="desk-table">
          <thead>
            <tr>
              <th scope="col">Fecha</th>
              <th scope="col" class="num">Nº</th>
              <th scope="col">Estado</th>
              <th scope="col">Tipo</th>
              <th scope="col" class="num">Piezas</th>
              <th scope="col" class="num">Lectura</th>
              <th scope="col">Publicada</th>
            </tr>
          </thead>
          <tbody>
            @for (e of items(); track e.id) {
              <tr>
                <td>
                  <a [routerLink]="['/admin/ediciones', e.editionDate]">{{
                    date(e.editionDate)
                  }}</a>
                </td>
                <td class="num">{{ e.number }}</td>
                <td>
                  <span
                    class="pill"
                    [class.is-good]="e.status === 'published'"
                    [class.is-info]="e.status === 'ready'"
                    >{{ statuses[e.status] }}</span
                  >
                </td>
                <td>{{ kinds[e.kind] }}</td>
                <td class="num">{{ e.pieces }}</td>
                <td class="num">{{ time(e.totalSeconds) }}</td>
                <td>{{ when(e.publishedAt) }}</td>
              </tr>
            } @empty {
              <tr>
                <td colspan="7">Aún no hay ediciones.</td>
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
export class EditionsPage {
  private readonly api = inject(AdminApi);
  protected readonly statuses = EDITION_STATUS_LABELS;
  protected readonly kinds = EDITION_KIND_LABELS;
  protected readonly date = longDate;
  protected readonly when = dateTime;
  protected readonly time = duration;
  protected readonly items = signal<AdminEditionListItem[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly failed = signal(false);
  protected readonly today = signal<string | null>(null);

  constructor() {
    void this.load(false);
    this.api.overview().then(
      (o) => this.today.set(o.today),
      () => undefined,
    );
  }

  protected tomorrow(today: string): string {
    return addDays(today, 1);
  }

  protected async load(more: boolean): Promise<void> {
    try {
      const page = await this.api.editions(more ? this.nextCursor() : null);
      this.items.set(more ? [...this.items(), ...page.items] : page.items);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    }
  }
}
