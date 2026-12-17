import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { AdminApi } from './admin-api';
import {
  AdminOverview,
  ArticleStatus,
  EDITION_KIND_LABELS,
  EDITION_STATUS_LABELS,
  EditionSummary,
  STATUS_LABELS,
  longDate,
  usd,
} from './admin.models';

const SHOWN: ArticleStatus[] = ['pendingReview', 'approved', 'published', 'rejected'];

/** Resumen de la mesa: ediciones de hoy y mañana, cola, reserva educativa, gasto de IA y avisos. */
@Component({
  selector: 'mb-admin-overview',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Resumen</h1>
    @if (data(); as o) {
      @if (o.alerts.length > 0) {
        <h2 class="visually-hidden">Avisos</h2>
        <ul class="alerts" aria-label="Avisos">
          @for (alert of o.alerts; track alert) {
            <li>{{ alert }}</li>
          }
        </ul>
      }
      <div class="cards">
        <section class="card" aria-labelledby="c-current">
          <h2 id="c-current" class="meta">Edición vigente</h2>
          <p class="figure">{{ o.current ? 'Nº ' + o.current.number : '—' }}</p>
          <p class="meta">{{ describe(o.current) }}</p>
        </section>
        <section class="card" aria-labelledby="c-tomorrow">
          <h2 id="c-tomorrow" class="meta">Mañana</h2>
          <p class="figure">{{ o.tomorrow ? statusLabel(o.tomorrow) : 'Sin preparar' }}</p>
          <p class="meta">
            <a [routerLink]="['/admin/ediciones', tomorrowDate(o)]">Abrir la edición de mañana</a>
          </p>
        </section>
        <section class="card" aria-labelledby="c-queue">
          <h2 id="c-queue" class="meta">En revisión</h2>
          <p class="figure">{{ o.articlesByStatus.pendingReview ?? 0 }}</p>
          <p class="meta"><a routerLink="/admin/articulos">Ir a la cola</a></p>
        </section>
        <section class="card" aria-labelledby="c-reserve">
          <h2 id="c-reserve" class="meta">Reserva educativa</h2>
          <p class="figure">{{ o.educationalReserve }} / {{ o.reserveTarget }}</p>
          <p class="meta">Explicativos aprobados sin usar</p>
        </section>
        <section class="card" aria-labelledby="c-ai">
          <h2 id="c-ai" class="meta">IA hoy</h2>
          <p class="figure">{{ money(o.ai.spentTodayUsd) }}</p>
          <p class="meta">
            de {{ money(o.ai.dailyBudgetUsd) }} · <a routerLink="/admin/ia">detalle</a>
          </p>
        </section>
      </div>

      <h2>Artículos por estado</h2>
      <table class="desk-table">
        <thead>
          <tr>
            <th scope="col">Estado</th>
            <th scope="col" class="num">Artículos</th>
          </tr>
        </thead>
        <tbody>
          @for (status of shown; track status) {
            <tr>
              <th scope="row">{{ labels[status] }}</th>
              <td class="num">{{ o.articlesByStatus[status] ?? 0 }}</td>
            </tr>
          }
        </tbody>
      </table>
    } @else if (failed()) {
      <p role="alert">No se ha podido cargar el resumen.</p>
    } @else {
      <p role="status">Cargando…</p>
    }
  `,
})
export class OverviewPage {
  private readonly api = inject(AdminApi);
  protected readonly data = signal<AdminOverview | null>(null);
  protected readonly failed = signal(false);
  protected readonly shown = SHOWN;
  protected readonly labels = STATUS_LABELS;
  protected readonly money = usd;

  constructor() {
    this.api.overview().then(
      (o) => this.data.set(o),
      () => this.failed.set(true),
    );
  }

  protected describe(edition: EditionSummary | null): string {
    if (!edition) return 'Todavía no se ha publicado ninguna.';
    return `${longDate(edition.editionDate)} · ${EDITION_KIND_LABELS[edition.kind]} · ${edition.pieces} piezas`;
  }

  protected statusLabel(edition: EditionSummary): string {
    return `${EDITION_STATUS_LABELS[edition.status]} · ${edition.pieces} piezas`;
  }

  protected tomorrowDate(o: AdminOverview): string {
    const date = new Date(`${o.today}T00:00:00Z`);
    date.setUTCDate(date.getUTCDate() + 1);
    return date.toISOString().slice(0, 10);
  }
}
