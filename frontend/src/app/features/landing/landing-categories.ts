import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of, startWith } from 'rxjs';

import { CategoriesService } from '../../core/api/categories.service';
import { Category } from '../../core/api/category';
import { CategoryKicker } from '../../shared/ui/category-kicker/category-kicker';

type CategoriesState =
  { status: 'loading' } | { status: 'ready'; items: Category[] } | { status: 'error' };

/**
 * Rejilla de categorías de la landing. Las categorías se gestionan en BD, así que se piden a la API;
 * la landing la carga con @defer, por lo que solo se ejecuta en el navegador (no en el prerender).
 */
@Component({
  selector: 'mb-landing-categories',
  imports: [CategoryKicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @switch (state().status) {
      @case ('loading') {
        <p class="status" role="status">Cargando categorías…</p>
      }
      @case ('error') {
        <p class="status" role="alert">
          No hemos podido cargar las categorías. Inténtalo de nuevo en un momento.
        </p>
      }
      @default {
        @let s = state();
        @if (s.status === 'ready') {
          <ul class="categories">
            @for (category of s.items; track category.id) {
              <li>
                <mb-category-kicker [name]="category.name" [accent]="category.accentToken" />
                <p>{{ category.description }}</p>
              </li>
            }
          </ul>
        }
      }
    }
  `,
  styles: `
    .status {
      font-family: var(--font-sans);
      font-size: var(--fs-ui);
      color: var(--c-ink-3);
    }
    .categories {
      list-style: none;
      margin: 0;
      padding: 0;
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(min(100%, 17rem), 1fr));
      border-top: var(--rule-thin);
    }
    li {
      display: grid;
      gap: var(--sp-2);
      align-content: start;
      padding: var(--sp-5) var(--sp-4) var(--sp-5) 0;
      border-bottom: var(--rule-thin);
    }
    p {
      margin: 0;
      font-size: var(--fs-ui);
      color: var(--c-ink-2);
    }
  `,
})
export class LandingCategories {
  protected readonly state = toSignal(
    inject(CategoriesService)
      .list()
      .pipe(
        map((items): CategoriesState => ({ status: 'ready', items })),
        startWith<CategoriesState>({ status: 'loading' }),
        catchError(() => of<CategoriesState>({ status: 'error' })),
      ),
    { requireSync: true },
  );
}
