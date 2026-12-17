import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';

import { AdminApi } from './admin-api';
import {
  AdminArticleListItem,
  ArticleStatus,
  KIND_LABELS,
  STATUS_LABELS,
  dateTime,
  duration,
} from './admin.models';

const FILTERS: (ArticleStatus | 'all')[] = [
  'pendingReview',
  'approved',
  'published',
  'rejected',
  'archived',
  'all',
];

/** Cola de revisión: filtro por estado, afirmaciones clave sin respaldo a la vista, paginación por cursor. */
@Component({
  selector: 'mb-admin-articles',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Artículos</h1>
    <div class="toolbar">
      <div class="field">
        <label for="status-filter">Estado</label>
        <select
          id="status-filter"
          [value]="filter()"
          (change)="changeFilter($any($event.target).value)"
        >
          @for (f of filters; track f) {
            <option [value]="f">{{ f === 'all' ? 'Todos' : labels[f] }}</option>
          }
        </select>
      </div>
    </div>

    @if (failed()) {
      <p role="alert">No se ha podido cargar la lista.</p>
    } @else if (loaded() && items().length === 0) {
      <p>No hay artículos en este estado.</p>
    } @else {
      <div class="table-scroll" role="region" aria-label="Tabla de artículos" tabindex="0">
        <table class="desk-table">
          <caption>
            {{
              items().length
            }}
            artículo(s){{
              nextCursor() ? ' (hay más)' : ''
            }}
          </caption>
          <thead>
            <tr>
              <th scope="col">Titular</th>
              <th scope="col">Tipo</th>
              <th scope="col">Sección</th>
              <th scope="col">Estado</th>
              <th scope="col" class="num">Calidad</th>
              <th scope="col" class="num">Afirmaciones clave</th>
              <th scope="col" class="num">Lectura</th>
              <th scope="col">Actualizado</th>
            </tr>
          </thead>
          <tbody>
            @for (a of items(); track a.id) {
              <tr>
                <td>
                  <a [routerLink]="['/admin/articulos', a.id]">{{ a.headline }}</a>
                  @if (a.isSensitive) {
                    <span class="pill is-warn">Sensible</span>
                  }
                </td>
                <td>{{ kinds[a.kind] }}</td>
                <td>{{ a.category }}</td>
                <td>
                  <span class="pill" [class]="pillFor(a.status)">{{ labels[a.status] }}</span>
                </td>
                <td class="num">{{ a.qualityScore === null ? '—' : a.qualityScore.toFixed(2) }}</td>
                <td class="num">
                  {{ a.keyClaims }}
                  @if (a.unbackedKeyClaims > 0) {
                    <span class="pill is-bad">{{ a.unbackedKeyClaims }} sin respaldo</span>
                  }
                </td>
                <td class="num">{{ time(a.readingTimeSeconds) }}</td>
                <td>{{ when(a.updatedAt) }}</td>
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
export class ArticlesPage {
  private readonly api = inject(AdminApi);
  private readonly router = inject(Router);
  protected readonly filters = FILTERS;
  protected readonly labels = STATUS_LABELS;
  protected readonly kinds = KIND_LABELS;
  protected readonly time = duration;
  protected readonly when = dateTime;
  protected readonly filter = signal<ArticleStatus | 'all'>('pendingReview');
  protected readonly items = signal<AdminArticleListItem[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly loaded = signal(false);
  protected readonly failed = signal(false);

  constructor() {
    const initial = inject(ActivatedRoute).snapshot.queryParamMap.get('estado');
    if (initial && FILTERS.includes(initial as ArticleStatus))
      this.filter.set(initial as ArticleStatus);
    void this.load(false);
  }

  protected changeFilter(value: ArticleStatus | 'all'): void {
    this.filter.set(value);
    void this.router.navigate([], { queryParams: { estado: value }, replaceUrl: true });
    void this.load(false);
  }

  protected async load(more: boolean): Promise<void> {
    const f = this.filter();
    try {
      const page = await this.api.articles(f === 'all' ? null : f, more ? this.nextCursor() : null);
      this.items.set(more ? [...this.items(), ...page.items] : page.items);
      this.nextCursor.set(page.nextCursor);
      this.failed.set(false);
    } catch {
      this.failed.set(true);
    } finally {
      this.loaded.set(true);
    }
  }

  protected pillFor(status: ArticleStatus): string {
    return status === 'approved' || status === 'published'
      ? 'pill is-good'
      : status === 'pendingReview'
        ? 'pill is-info'
        : status === 'rejected'
          ? 'pill is-bad'
          : 'pill';
  }
}
