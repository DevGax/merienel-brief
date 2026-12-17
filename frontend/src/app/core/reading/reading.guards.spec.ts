import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  UrlTree,
  convertToParamMap,
  provideRouter,
} from '@angular/router';

import { AuthService } from '../auth/auth.service';
import { ReadingApi } from './reading-api';
import { readingAvailableGuard } from './reading.guards';
import { ReadingState } from './reading.models';

function setup(auth: Promise<string>, state: ReadingState) {
  const calls: string[] = [];
  let releaseAuth = () => undefined as void;
  const ready = new Promise<void>((resolve) => (releaseAuth = resolve));
  const api = {
    status: () => {
      calls.push('status');
      return Promise.resolve({ state, remainingSeconds: 0, consumedSeconds: 0 });
    },
    prefetch: (slug: string | null) => calls.push(`prefetch:${slug ?? 'edition'}`),
  };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      { provide: AuthService, useValue: { whenReady: () => ready.then(() => auth) } },
      { provide: ReadingApi, useValue: api },
    ],
  });
  return { calls, releaseAuth };
}

function run(slug: string | null, loadComponent?: () => Promise<unknown>) {
  const route = {
    paramMap: convertToParamMap(slug ? { slug } : {}),
    routeConfig: { loadComponent },
  } as unknown as ActivatedRouteSnapshot;
  return TestBed.runInInjectionContext(() =>
    readingAvailableGuard(route, { url: '/hoy' } as RouterStateSnapshot),
  ) as Promise<boolean | UrlTree>;
}

describe('readingAvailableGuard', () => {
  it('no pregunta por el tiempo hasta que la sesión está restaurada, pero ya baja el código', async () => {
    const { calls, releaseAuth } = setup(Promise.resolve('authenticated'), 'available');
    let codeRequested = false;
    const result = run('pieza', () => {
      codeRequested = true;
      return Promise.resolve({});
    });
    await Promise.resolve();
    expect(codeRequested).toBe(true);
    expect(calls).toEqual([]);

    releaseAuth();
    expect(await result).toBe(true);
    expect(calls).toEqual(['status', 'prefetch:pieza']);
  });

  it('con el tiempo agotado lleva al cierre y no adelanta datos que se negarían', async () => {
    const { calls, releaseAuth } = setup(Promise.resolve('authenticated'), 'exhausted');
    releaseAuth();
    const result = await run(null);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/cierre');
    expect(calls).toEqual(['status']);
  });

  it('sin sesión no llama a la API (authGuard decide)', async () => {
    const { calls, releaseAuth } = setup(Promise.resolve('anonymous'), 'available');
    releaseAuth();
    expect(await run(null)).toBe(true);
    expect(calls).toEqual([]);
  });
});
