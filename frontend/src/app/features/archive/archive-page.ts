import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { ReadingApi } from '../../core/reading/reading-api';
import {
  ArchiveEditionItem,
  ArchiveReadingPolicy,
  longDate,
} from '../../core/reading/reading.models';
import { CategoryKicker } from '../../shared/ui/category-kicker/category-kicker';

/**
 * Archivo (docs/UX_UI.md §4.7, M8): las ediciones que ya no son la de hoy, de la más reciente a la
 * más antigua, en páginas. Cómo se leen depende de la política del archivo (ADR-005, ADR-030).
 */
@Component({
  selector: 'mb-archive-page',
  imports: [RouterLink, CategoryKicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>El archivo</h1>
    <p class="intro">
      Todas las ediciones anteriores, tal como se publicaron.
      @if (policy(); as p) {
        <span data-testid="archive-policy">{{
          p === 'unlimited'
            ? 'Se leen sin límite de tiempo.'
            : 'Leerlas descuenta de tus diez minutos de hoy.'
        }}</span>
      }
      ¿Buscas un tema concreto? <a routerLink="/buscar">Busca en todo lo publicado</a>.
    </p>

    @if (items().length) {
      <ol class="editions" aria-label="Ediciones anteriores">
        @for (item of items(); track item.id) {
          <li>
            <p class="dateline">{{ date(item.editionDate) }} · Edición nº {{ item.number }}</p>
            <h2>
              <a [routerLink]="'/archivo/' + item.editionDate">{{ item.title }}</a>
            </h2>
            @if (item.leadHeadline) {
              <p class="lead">
                @if (item.leadCategory; as category) {
                  <mb-category-kicker [name]="category.name" [accent]="category.accentToken" />
                }
                {{ item.leadHeadline }}
              </p>
            }
            <p class="meta">{{ item.pieces }} pieza{{ item.pieces === 1 ? '' : 's' }}</p>
          </li>
        }
      </ol>
    }

    @switch (state()) {
      @case ('loading') {
        <p role="status">Cargando el archivo…</p>
      }
      @case ('error') {
        <p role="alert">No se ha podido cargar el archivo.</p>
        <button type="button" class="button secondary" (click)="more()">Reintentar</button>
      }
      @case ('ready') {
        @if (items().length === 0) {
          <p class="empty">
            Todavía no hay ediciones anteriores. Empieza por <a routerLink="/hoy">la de hoy</a>.
          </p>
        } @else if (hasMore()) {
          <button type="button" class="button secondary" (click)="more()">
            Ediciones anteriores
          </button>
        }
      }
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: var(--container-narrow);
      margin-inline: auto;
      padding: var(--sp-8) var(--gutter) var(--sp-9);
    }
    h1 {
      font-size: var(--fs-h1);
      font-variation-settings: 'opsz' 72;
      margin-block-end: var(--sp-3);
    }
    .intro {
      margin: 0 0 var(--sp-6);
      color: var(--c-ink-2);
    }
    .editions {
      list-style: none;
      margin: 0 0 var(--sp-6);
      padding: 0;
      border-top: var(--rule-strong);
    }
    li {
      padding-block: var(--sp-5);
      border-bottom: var(--rule-thin);
    }
    .dateline,
    .meta {
      margin: 0;
      font-family: var(--font-sans);
      font-size: var(--fs-meta);
      color: var(--c-ink-3);
    }
    .dateline {
      font-weight: 600;
      letter-spacing: 0.12em;
      text-transform: uppercase;
      color: var(--c-ink-2);
    }
    h2 {
      margin: var(--sp-2) 0;
      font-size: var(--fs-h3);
    }
    h2 a {
      color: inherit;
    }
    .lead {
      margin: 0 0 var(--sp-2);
      color: var(--c-ink-2);
    }
    .empty {
      color: var(--c-ink-2);
    }
  `,
})
export class ArchivePage {
  private readonly api = inject(ReadingApi);

  protected readonly items = signal<ArchiveEditionItem[]>([]);
  protected readonly policy = signal<ArchiveReadingPolicy | null>(null);
  protected readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  private readonly cursor = signal<string | null>(null);
  protected readonly hasMore = computed(() => this.cursor() !== null);

  constructor() {
    void this.more();
  }

  protected date(isoDate: string): string {
    return longDate(isoDate);
  }

  protected async more(): Promise<void> {
    this.state.set('loading');
    try {
      const page = await this.api.archiveEditions(this.cursor());
      this.items.update((items) => [...items, ...page.items]);
      this.cursor.set(page.nextCursor);
      this.policy.set(page.readingPolicy);
      this.state.set('ready');
    } catch {
      this.state.set('error');
    }
  }
}
