import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';

import { ThemeService } from './theme.service';

describe('ThemeService', () => {
  beforeEach(() => {
    localStorage.clear();
    document.documentElement.removeAttribute('data-theme');
  });

  function create() {
    const service = TestBed.inject(ThemeService);
    TestBed.tick();
    return { service, root: TestBed.inject(DOCUMENT).documentElement };
  }

  it('sigue al sistema por defecto, sin forzar data-theme', () => {
    const { service, root } = create();

    expect(service.preference()).toBe('system');
    expect(root.hasAttribute('data-theme')).toBe(false);
  });

  it('recorre sistema → claro → oscuro → sistema y lo refleja en <html>', () => {
    const { service, root } = create();

    service.cycle();
    TestBed.tick();
    expect(root.getAttribute('data-theme')).toBe('light');

    service.cycle();
    TestBed.tick();
    expect(root.getAttribute('data-theme')).toBe('dark');
    expect(localStorage.getItem('mb-theme')).toBe('dark');

    service.cycle();
    TestBed.tick();
    expect(root.hasAttribute('data-theme')).toBe(false);
    expect(localStorage.getItem('mb-theme')).toBeNull();
  });

  it('recupera la preferencia guardada', () => {
    localStorage.setItem('mb-theme', 'dark');

    const { service, root } = create();

    expect(service.preference()).toBe('dark');
    expect(root.getAttribute('data-theme')).toBe('dark');
  });

  it('ignora valores guardados no válidos', () => {
    localStorage.setItem('mb-theme', 'morado');

    expect(create().service.preference()).toBe('system');
  });
});
