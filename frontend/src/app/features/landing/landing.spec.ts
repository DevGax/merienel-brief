import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { Landing } from './landing';
import { SAMPLE_STORIES } from './samples';

describe('Landing', () => {
  async function render() {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(Landing);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('tiene un único h1 con el lema', async () => {
    const host = await render();

    const h1 = host.querySelectorAll('h1');
    expect(h1.length).toBe(1);
    expect(h1[0].textContent).toContain('Diez minutos al día.');
  });

  it('marca todas las piezas de ejemplo como «Muestra» y enlaza su fuente', async () => {
    const host = await render();

    const cards = host.querySelectorAll('mb-story-card');
    expect(cards.length).toBe(SAMPLE_STORIES.length);
    cards.forEach((card) => {
      expect(card.querySelector('.label')?.textContent?.trim()).toBe('Muestra');
      expect(card.querySelector('a[href^="https://"]')).not.toBeNull();
    });
  });

  it('las piezas de muestra usan acentos de categoría existentes', () => {
    for (const story of SAMPLE_STORIES) {
      expect(story.accentToken).toMatch(/^cat-[a-z0-9-]+$/);
      expect(story.sourceUrl).toMatch(/^https:\/\//);
    }
  });
});
