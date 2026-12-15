import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';

import { CategoriesService } from './categories.service';
import { Category } from './category';

describe('CategoriesService', () => {
  let service: CategoriesService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(CategoriesService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('pide las categorías a la API versionada', async () => {
    const expected: Category[] = [
      {
        id: '1',
        slug: 'historia',
        name: 'Historia',
        description: '',
        sortOrder: 3,
        accentToken: 'cat-historia',
      },
    ];

    const result = firstValueFrom(service.list());
    const req = http.expectOne('/api/v1/categories');
    expect(req.request.method).toBe('GET');
    req.flush(expected);

    expect(await result).toEqual(expected);
  });
});
