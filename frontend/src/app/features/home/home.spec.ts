import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { Home } from './home';

describe('Home', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Home],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function render() {
    const fixture = TestBed.createComponent(Home);
    fixture.detectChanges();
    return fixture;
  }

  it('muestra las categorías recibidas en orden', async () => {
    const fixture = render();
    expect(fixture.nativeElement.textContent).toContain('Cargando categorías');

    http.expectOne('/api/v1/categories').flush([
      {
        id: '1',
        slug: 'historia',
        name: 'Historia y civilizaciones',
        description: 'Pueblos.',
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
    ]);
    await fixture.whenStable();

    const titles = [
      ...(fixture.nativeElement as HTMLElement).querySelectorAll('.categories h3'),
    ].map((h) => h.textContent);
    expect(titles).toEqual(['Historia y civilizaciones', 'Ciencia y descubrimientos']);
  });

  it('muestra un mensaje accesible si la API falla', async () => {
    const fixture = render();

    http
      .expectOne('/api/v1/categories')
      .flush('fallo', { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    const alert = (fixture.nativeElement as HTMLElement).querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('No hemos podido cargar las categorías');
  });
});
