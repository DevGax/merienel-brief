import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { ReadingApi } from './reading-api';

describe('ReadingApi (archivo y búsqueda)', () => {
  let api: ReadingApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(ReadingApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('pagina el archivo con el cursor solo cuando lo hay', async () => {
    const first = api.archiveEditions(null);
    http.expectOne('/api/v1/archive/editions').flush({ items: [], nextCursor: null });
    await first;

    const next = api.archiveEditions('2026-12-10');
    http
      .expectOne('/api/v1/archive/editions?cursor=2026-12-10')
      .flush({ items: [], nextCursor: null });
    await next;
  });

  it('pide la edición y el artículo del archivo por fecha y slug escapados', async () => {
    const edition = api.archiveEdition('2026-12-14');
    http.expectOne('/api/v1/archive/editions/2026-12-14').flush({});
    await edition;

    const article = api.archiveArticle('una pieza');
    http.expectOne('/api/v1/archive/articles/una%20pieza').flush({});
    await article;
  });

  it('busca con la consulta y, si la hay, la sección', async () => {
    const plain = api.search('energía de fusión');
    const req = http.expectOne((r) => r.url === '/api/v1/search');
    expect(req.request.params.get('q')).toBe('energía de fusión');
    expect(req.request.params.has('category')).toBe(false);
    req.flush({ query: 'energía de fusión', results: [] });
    await plain;

    const filtered = api.search('acueducto', 'historia');
    const req2 = http.expectOne((r) => r.url === '/api/v1/search');
    expect(req2.request.params.get('category')).toBe('historia');
    req2.flush({ query: 'acueducto', results: [] });
    await filtered;
  });
});
