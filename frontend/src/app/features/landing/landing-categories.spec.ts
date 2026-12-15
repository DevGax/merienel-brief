import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { Category } from '../../core/api/category';
import { LandingCategories } from './landing-categories';

describe('LandingCategories', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function create() {
    const fixture = TestBed.createComponent(LandingCategories);
    await fixture.whenStable();
    return fixture;
  }

  it('muestra el estado de carga y después las categorías', async () => {
    const fixture = await create();
    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('[role="status"]')?.textContent).toContain('Cargando');

    const items: Category[] = [
      {
        id: '1',
        slug: 'historia',
        name: 'Historia y civilizaciones',
        description: 'Pueblos e imperios.',
        sortOrder: 3,
        accentToken: 'cat-historia',
      },
      {
        id: '2',
        slug: 'ciencia',
        name: 'Ciencia y descubrimientos',
        description: 'Hallazgos.',
        sortOrder: 5,
        accentToken: 'cat-ciencia',
      },
    ];
    http.expectOne('/api/v1/categories').flush(items);
    await fixture.whenStable();

    const listItems = host.querySelectorAll('li');
    expect(listItems.length).toBe(2);
    expect(listItems[0].textContent).toContain('Historia y civilizaciones');
    expect(host.querySelector('[role="status"]')).toBeNull();
  });

  it('avisa si la API falla', async () => {
    const fixture = await create();

    http
      .expectOne('/api/v1/categories')
      .flush('error', { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();

    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[role="alert"]')?.textContent,
    ).toContain('No hemos podido cargar las categorías');
  });
});
