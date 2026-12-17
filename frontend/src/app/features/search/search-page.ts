import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';

import { CategoriesService } from '../../core/api/categories.service';
import { problemCode, problemOf } from '../../core/api/problem';
import { ReadingApi } from '../../core/reading/reading-api';
import {
  SearchResult,
  articleLink,
  longDate,
  readingMinutes,
} from '../../core/reading/reading.models';
import { CategoryKicker } from '../../shared/ui/category-kicker/category-kicker';

const MIN_QUERY = 2;

/**
 * Búsqueda (docs/UX_UI.md §4.8, M8): texto completo en español sobre todo lo publicado, sin tildes
 * ni plurales que estorben. La consulta vive en la URL (`/buscar?q=…&categoria=…`) para poder
 * compartirla y volver atrás. Los resultados enseñan titular y resumen; abrir uno sigue las reglas
 * de lectura de la edición o del archivo.
 */
@Component({
  selector: 'mb-search-page',
  imports: [RouterLink, CategoryKicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Buscar</h1>
    <form class="form search" role="search" (submit)="submit($event)">
      <div class="field query">
        <label for="q">Qué quieres encontrar</label>
        <input
          id="q"
          name="q"
          type="search"
          autocomplete="off"
          maxlength="200"
          aria-describedby="q-hint"
          [value]="draft()"
          (input)="draft.set(asValue($event))"
        />
      </div>
      <div class="field">
        <label for="categoria">Sección</label>
        <select id="categoria" name="categoria" (change)="category.set(asValue($event))">
          <option value="" [selected]="!category()">Todas</option>
          @for (c of categories(); track c.slug) {
            <option [value]="c.slug" [selected]="category() === c.slug">{{ c.name }}</option>
          }
        </select>
      </div>
      <button type="submit" class="button">Buscar</button>
    </form>
    <p id="q-hint" class="hint search-hint">
      Por ejemplo: acueducto, energía de fusión, «primera vuelta».
    </p>

    <section aria-labelledby="resultados" aria-live="polite">
      <h2 id="resultados" class="visually-hidden">Resultados</h2>
      @switch (state()) {
        @case ('loading') {
          <p role="status">Buscando…</p>
        }
        @case ('short') {
          <p class="hint" role="status">Escribe al menos {{ min }} letras.</p>
        }
        @case ('error') {
          <p role="alert">No se ha podido completar la búsqueda. Inténtalo de nuevo.</p>
        }
        @case ('busy') {
          <p role="alert">Demasiadas búsquedas seguidas. Espera un minuto.</p>
        }
        @case ('ready') {
          <p class="count" role="status" data-testid="search-count">
            @if (results().length === 0) {
              Nada publicado coincide con «{{ q() }}».
            } @else {
              {{ results().length }} resultado{{ results().length === 1 ? '' : 's' }} para «{{
                q()
              }}»
            }
          </p>
          <ul class="results">
            @for (r of results(); track r.articleId) {
              <li>
                <mb-category-kicker [name]="r.category.name" [accent]="r.category.accentToken" />
                <h3>
                  <a [routerLink]="link(r)">{{ r.headline }}</a>
                </h3>
                <p class="summary">{{ r.summary }}</p>
                <p class="meta">
                  {{ minutes(r) }} min ·
                  {{ r.inCurrentEdition ? 'en la edición de hoy' : 'edición del ' + date(r) }}
                </p>
              </li>
            }
          </ul>
        }
      }
    </section>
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
    }
    .search {
      display: flex;
      flex-wrap: wrap;
      align-items: flex-end;
      gap: var(--sp-4);
      margin-block: var(--sp-5) var(--sp-2);
    }
    .query {
      flex: 1 1 16rem;
    }
    .search > .field:not(.query) {
      flex: 0 1 12rem;
    }
    .search-hint {
      margin-block-end: var(--sp-6);
    }
    .count {
      font-family: var(--font-sans);
      font-size: var(--fs-ui);
      color: var(--c-ink-2);
    }
    .results {
      list-style: none;
      margin: 0;
      padding: 0;
    }
    .results li {
      padding-block: var(--sp-5);
      border-bottom: var(--rule-thin);
    }
    h3 {
      margin: var(--sp-2) 0;
      font-size: var(--fs-h3);
    }
    h3 a {
      color: inherit;
    }
    .summary {
      margin: 0 0 var(--sp-2);
      color: var(--c-ink-2);
    }
    .meta {
      margin: 0;
      font-family: var(--font-sans);
      font-size: var(--fs-meta);
      color: var(--c-ink-3);
    }
  `,
})
export class SearchPage {
  /** Parámetros de consulta `?q=` y `?categoria=`. */
  readonly q = input<string>();
  readonly categoria = input<string>();

  private readonly api = inject(ReadingApi);
  private readonly router = inject(Router);

  protected readonly min = MIN_QUERY;
  protected readonly categories = toSignal(
    inject(CategoriesService)
      .list()
      .pipe(catchError(() => of([]))),
    { initialValue: [] },
  );
  protected readonly draft = linkedSignal(() => this.q() ?? '');
  protected readonly category = linkedSignal(() => this.categoria() ?? '');
  protected readonly results = signal<SearchResult[]>([]);
  protected readonly state = signal<'idle' | 'loading' | 'short' | 'ready' | 'error' | 'busy'>(
    'idle',
  );
  private request = 0;

  constructor() {
    effect(() => void this.search(this.q()?.trim() ?? '', this.categoria() || null));
  }

  protected asValue(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }

  protected submit(event: Event): void {
    event.preventDefault();
    const q = this.draft().trim();
    void this.router.navigate(['/buscar'], {
      queryParams: { q: q || null, categoria: this.category() || null },
    });
  }

  protected link(r: SearchResult): string {
    return articleLink(r) ?? '/archivo';
  }

  protected minutes(r: SearchResult): number {
    return readingMinutes(r.readingTimeSeconds);
  }

  protected date(r: SearchResult): string {
    return longDate(r.editionDate);
  }

  private async search(q: string, category: string | null): Promise<void> {
    const request = ++this.request;
    if (!q) {
      this.state.set('idle');
      this.results.set([]);
      return;
    }
    if (q.length < MIN_QUERY) {
      this.state.set('short');
      this.results.set([]);
      return;
    }
    this.state.set('loading');
    try {
      const response = await this.api.search(q, category);
      if (request !== this.request) return;
      this.results.set(response.results);
      this.state.set('ready');
    } catch (error) {
      if (request !== this.request) return;
      const problem = problemOf(error);
      this.state.set(
        problem?.status === 429
          ? 'busy'
          : problemCode(problem) === 'invalid-query'
            ? 'short'
            : 'error',
      );
    }
  }
}
