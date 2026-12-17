import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { AuthService } from '../../core/auth/auth.service';
import { MfaService } from './mfa.service';

const session = (token: string) => ({
  accessToken: token,
  accessTokenExpiresAt: new Date(Date.now() + 10 * 60_000).toISOString(),
  user: {
    id: 'u1',
    email: 'a@example.com',
    displayName: null,
    roles: ['Editor'],
    mfaEnabled: true,
  },
  mfa: true,
});

describe('MfaService', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('al activar la verificación renueva el token para que la sesión cuente como verificada', async () => {
    const auth = TestBed.inject(AuthService);
    const enabling = TestBed.inject(MfaService).enable('123456');
    const request = http.expectOne('/api/v1/auth/mfa/enable');
    expect(request.request.headers.get('X-CSRF')).toBe('1');
    expect(request.request.body).toEqual({ code: '123456' });
    request.flush({ recoveryCodes: ['AAAAA-BBBBB'] });
    await Promise.resolve();
    await Promise.resolve();
    http.expectOne('/api/v1/auth/refresh').flush(session('t2'));

    expect(await enabling).toEqual(['AAAAA-BBBBB']);
    expect(auth.mfaVerified()).toBe(true);
  });

  it('desactivar exige contraseña y código, con la cabecera CSRF', async () => {
    const disabling = TestBed.inject(MfaService).disable('frase', '654321');
    const request = http.expectOne('/api/v1/auth/mfa/disable');
    expect(request.request.headers.get('X-CSRF')).toBe('1');
    expect(request.request.body).toEqual({ password: 'frase', code: '654321' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await Promise.resolve();
    await Promise.resolve();
    http.expectOne('/api/v1/auth/refresh').flush(null, { status: 204, statusText: 'No Content' });
    await disabling;
  });
});
