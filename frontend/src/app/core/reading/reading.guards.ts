import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { ReadingApi } from './reading-api';
import { ReadingTimer } from './reading-timer';

/**
 * Con los diez minutos agotados, la edición del día lleva a la pantalla de cierre hasta el reinicio
 * (docs/UX_UI.md §3). Es solo comodidad: la API ya niega los cuerpos con 403.
 */
export const readingAvailableGuard: CanActivateFn = async () => {
  const router = inject(Router);
  const timer = inject(ReadingTimer);
  try {
    const status = await inject(ReadingApi).status();
    timer.update(status);
    return status.state === 'exhausted' ? router.createUrlTree(['/cierre']) : true;
  } catch {
    return true;
  }
};
