import { TestBed } from '@angular/core/testing';

import { CategoryKicker } from './category-kicker';

describe('CategoryKicker', () => {
  async function render(accent?: string) {
    const fixture = TestBed.createComponent(CategoryKicker);
    fixture.componentRef.setInput('name', 'Historia y civilizaciones');
    if (accent !== undefined) fixture.componentRef.setInput('accent', accent);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('usa el token de acento de la categoría', async () => {
    const host = await render('cat-historia');

    expect(host.textContent).toContain('Historia y civilizaciones');
    expect(host.style.getPropertyValue('--kicker-color')).toBe(
      'var(--cat-historia, var(--c-accent))',
    );
  });

  it('ignora tokens mal formados y usa el acento general', async () => {
    const host = await render('red; background: url(x)');

    expect(host.style.getPropertyValue('--kicker-color')).toBe('');
  });
});
