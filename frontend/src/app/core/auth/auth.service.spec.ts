import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { HttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';

import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { safeReturnUrl } from './return-url';

const session = (token: string) => ({
  accessToken: token,
  accessTokenExpiresAt: new Date(Date.now() + 10 * 60_000).toISOString(),
  user: { id: 'u1', email: 'a@example.com', displayName: null, roles: ['Reader'] },
});

describe('AuthService', () => {
  let auth: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('queda anónimo cuando el servidor responde 204 (sin cookie)', async () => {
    const restoring = auth.restore();
    const request = http.expectOne('/api/v1/auth/refresh');
    expect(request.request.headers.get('X-CSRF')).toBe('1');
    request.flush(null, { status: 204, statusText: 'No Content' });
    await restoring;

    expect(auth.status()).toBe('anonymous');
    expect(await auth.whenReady()).toBe('anonymous');
  });

  it('whenReady refleja el estado actual, no solo el inicial', async () => {
    const restoring = auth.restore();
    http.expectOne('/api/v1/auth/refresh').flush(null, { status: 204, statusText: 'No Content' });
    await restoring;

    const login = auth.login('a@example.com', 'una frase larga');
    http.expectOne('/api/v1/auth/login').flush(session('t'));
    await login;

    expect(await auth.whenReady()).toBe('authenticated');
  });

  it('comparte un único refresh entre llamadas simultáneas', async () => {
    const first = auth.refresh();
    const second = auth.refresh();
    await Promise.resolve();
    http.expectOne('/api/v1/auth/refresh').flush(session('t1'));

    expect(await first).toBe(true);
    expect(await second).toBe(true);
    expect(auth.accessToken()).toBe('t1');
    expect(auth.isAuthenticated()).toBe(true);
  });

  it('añade el Bearer y repite una vez tras renovar la sesión ante un 401', async () => {
    const refreshing = auth.refresh();
    await Promise.resolve();
    http.expectOne('/api/v1/auth/refresh').flush(session('viejo'));
    await refreshing;

    const result = firstValueFrom(TestBed.inject(HttpClient).get<{ ok: boolean }>('/api/v1/me'));
    const firstTry = http.expectOne('/api/v1/me');
    expect(firstTry.request.headers.get('Authorization')).toBe('Bearer viejo');
    firstTry.flush(null, { status: 401, statusText: 'Unauthorized' });

    await new Promise((r) => setTimeout(r));
    http.expectOne('/api/v1/auth/refresh').flush(session('nuevo'));
    await new Promise((r) => setTimeout(r));
    const retry = http.expectOne('/api/v1/me');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer nuevo');
    retry.flush({ ok: true });

    expect(await result).toEqual({ ok: true });
  });

  it('no añade el Bearer a los endpoints de sesión', async () => {
    const refreshing = auth.refresh();
    await Promise.resolve();
    http.expectOne('/api/v1/auth/refresh').flush(session('t'));
    await refreshing;

    void auth.logout();
    const logout = http.expectOne('/api/v1/auth/logout');
    expect(logout.request.headers.has('Authorization')).toBe(false);
    logout.flush(null, { status: 204, statusText: 'No Content' });
  });
});

describe('safeReturnUrl', () => {
  it.each([
    ['/perfil', '/perfil'],
    ['/edicion?x=1', '/edicion?x=1'],
    ['//malicioso.example', '/perfil'],
    ['/\\malicioso.example', '/perfil'],
    ['https://malicioso.example', '/perfil'],
    [undefined, '/perfil'],
  ])('%s → %s', (value, expected) => {
    expect(safeReturnUrl(value)).toBe(expected);
  });
});
