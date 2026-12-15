import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Meta, Title } from '@angular/platform-browser';
import { Router, TitleStrategy, provideRouter } from '@angular/router';

import { PageMetaStrategy } from './page-meta.strategy';

@Component({ template: '' })
class Blank {}

describe('PageMetaStrategy', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: '', title: 'MERIENEL BRIEF', component: Blank },
          {
            path: 'concepto',
            title: 'El concepto',
            data: { description: 'Cómo funciona.' },
            component: Blank,
          },
        ]),
        { provide: TitleStrategy, useClass: PageMetaStrategy },
      ],
    });
  });

  it('compone el título de página y su descripción', async () => {
    await TestBed.inject(Router).navigateByUrl('/concepto');

    expect(TestBed.inject(Title).getTitle()).toBe('El concepto · MERIENEL BRIEF');
    expect(TestBed.inject(Meta).getTag('name="description"')?.content).toBe('Cómo funciona.');
  });

  it('usa el título de marca y la descripción por defecto en la portada', async () => {
    await TestBed.inject(Router).navigateByUrl('/');

    expect(TestBed.inject(Title).getTitle()).toBe('MERIENEL BRIEF — Diez minutos al día');
    expect(TestBed.inject(Meta).getTag('name="description"')?.content).toContain(
      'una edición al día',
    );
  });
});
