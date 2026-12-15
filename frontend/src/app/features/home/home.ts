import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of, startWith } from 'rxjs';

import { CategoriesService } from '../../core/api/categories.service';
import { Category } from '../../core/api/category';
import { Masthead } from '../../shared/ui/masthead/masthead';

type CategoriesState =
  { status: 'loading' } | { status: 'ready'; items: Category[] } | { status: 'error' };

/**
 * Portada provisional del hito M1: comprueba la cadena navegador → Caddy → API → PostgreSQL.
 * La landing definitiva se diseña en M2.
 */
@Component({
  selector: 'mb-home',
  imports: [Masthead],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home.html',
  styleUrl: './home.css',
})
export class Home {
  private readonly categories = inject(CategoriesService);

  protected readonly state = toSignal(
    this.categories.list().pipe(
      map((items): CategoriesState => ({ status: 'ready', items })),
      startWith<CategoriesState>({ status: 'loading' }),
      catchError(() => of<CategoriesState>({ status: 'error' })),
    ),
    { requireSync: true },
  );
}
