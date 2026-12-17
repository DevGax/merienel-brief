import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  UrlTree,
  provideRouter,
} from '@angular/router';

import { AuthService } from '../../core/auth/auth.service';
import { roleGuard } from './role.guard';

function withRoles(roles: string[], mfa = true) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      {
        provide: AuthService,
        useValue: {
          whenReady: () => Promise.resolve('authenticated'),
          user: () => ({ roles }),
          mfaVerified: () => mfa,
        },
      },
    ],
  });
}

function run(...roles: string[]) {
  return TestBed.runInInjectionContext(() =>
    roleGuard(...roles)({} as ActivatedRouteSnapshot, { url: '/admin' } as RouterStateSnapshot),
  ) as Promise<boolean | UrlTree>;
}

describe('roleGuard', () => {
  it('deja pasar a un editor', async () => {
    withRoles(['Reader', 'Editor']);
    expect(await run('Editor', 'Admin')).toBe(true);
  });

  it('devuelve a un lector a la edición del día', async () => {
    withRoles(['Reader']);
    const result = await run('Editor', 'Admin');
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/hoy');
  });

  it('lleva a un editor sin verificación en dos pasos a configurarla en su perfil', async () => {
    withRoles(['Reader', 'Editor'], false);
    const result = await run('Editor', 'Admin');
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe(
      '/perfil?verificacion=requerida#verificacion',
    );
  });

  it('reserva los ajustes al Admin', async () => {
    withRoles(['Reader', 'Editor']);
    expect(await run('Admin')).not.toBe(true);
  });
});
