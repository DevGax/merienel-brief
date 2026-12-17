import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { AdminApi } from './admin-api';
import { addDays, duration, longDate } from './admin.models';

describe('AdminApi', () => {
  let api: AdminApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(AdminApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('filtra la cola por estado y omite los parámetros vacíos', async () => {
    const result = api.articles('pendingReview', null);
    const req = http.expectOne((r) => r.url === '/api/v1/admin/articles');
    expect(req.request.params.get('status')).toBe('pendingReview');
    expect(req.request.params.has('cursor')).toBe(false);
    req.flush({ items: [], nextCursor: null });
    expect((await result).items).toEqual([]);
  });

  it('envía la decisión con su nota', async () => {
    const result = api.decide('a1', 'reject', 'Enfoque engañoso');
    const req = http.expectOne('/api/v1/admin/articles/a1/review');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ decision: 'reject', notes: 'Enfoque engañoso' });
    req.flush({});
    await result;
  });

  it('publica con la confirmación de edición reducida', async () => {
    const result = api.publish('2026-12-16', true);
    const req = http.expectOne('/api/v1/admin/editions/2026-12-16/publish');
    expect(req.request.body).toEqual({ confirmReduced: true });
    req.flush({ published: true, alreadyPublished: false, detail: null });
    expect((await result).published).toBe(true);
  });

  it('guarda los ajustes con la versión leída', async () => {
    const values = {} as never;
    const result = api.saveSettings(values, 3);
    const req = http.expectOne('/api/v1/admin/settings');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ values, version: 3 });
    req.flush({});
    await result;
  });
});

describe('formatos de la mesa', () => {
  it('expresa la duración en minutos y segundos', () => {
    expect(duration(45)).toBe('45 s');
    expect(duration(120)).toBe('2 min');
    expect(duration(150)).toBe('2 min 30 s');
  });

  it('suma días cruzando meses y años sin depender de la zona horaria', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });

  it('escribe la fecha larga en español', () => {
    expect(longDate('2026-12-16')).toBe('miércoles, 16 de diciembre');
  });
});
