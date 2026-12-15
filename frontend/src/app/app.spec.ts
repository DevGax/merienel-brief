import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { App } from './app';

describe('App', () => {
  it('monta la estructura accesible: salto al contenido, cabecera, main y pie', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const host = fixture.nativeElement as HTMLElement;

    const skip = host.querySelector<HTMLAnchorElement>('a.skip-link');
    expect(skip?.getAttribute('href')).toBe('#contenido');
    expect(host.querySelector('main#contenido router-outlet')).not.toBeNull();
    expect(host.querySelector('header nav[aria-label="Principal"]')).not.toBeNull();
    expect(host.querySelector('footer nav[aria-label="Información legal"]')).not.toBeNull();
  });
});
