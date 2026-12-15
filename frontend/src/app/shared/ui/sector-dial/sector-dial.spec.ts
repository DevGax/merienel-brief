import { TestBed } from '@angular/core/testing';

import { SectorDial, sectorPath } from './sector-dial';

describe('sectorPath', () => {
  it('dibuja el sexto de hora (10 min = 60°) hasta las 2', () => {
    expect(sectorPath(10)).toBe('M50 50 L50 6 A44 44 0 0 1 88.11 28 Z');
  });

  it('usa el arco largo a partir de media hora', () => {
    expect(sectorPath(45)).toContain('A44 44 0 1 1');
  });

  it('acota los valores fuera de rango', () => {
    expect(sectorPath(-5)).toBe('');
    expect(sectorPath(90)).toBe(sectorPath(60));
  });
});

describe('SectorDial', () => {
  it('es decorativo sin etiqueta y una imagen accesible con ella', async () => {
    const fixture = TestBed.createComponent(SectorDial);
    await fixture.whenStable();
    const host = fixture.nativeElement as HTMLElement;
    expect(host.getAttribute('aria-hidden')).toBe('true');
    expect(host.querySelectorAll('line').length).toBe(60);

    fixture.componentRef.setInput('label', 'Diez minutos');
    await fixture.whenStable();
    expect(host.getAttribute('role')).toBe('img');
    expect(host.getAttribute('aria-label')).toBe('Diez minutos');
    expect(host.hasAttribute('aria-hidden')).toBe(false);
  });
});
