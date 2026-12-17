import { articleLink, longDate, readingMinutes } from './reading.models';

describe('reading.models', () => {
  it('enlaza una pieza de hoy a /hoy y una pasada a su edición del archivo', () => {
    expect(articleLink({ slug: 'a', inCurrentEdition: true, editionDate: '2026-12-17' })).toBe(
      '/hoy/a',
    );
    expect(articleLink({ slug: 'b', inCurrentEdition: false, editionDate: '2026-12-16' })).toBe(
      '/archivo/2026-12-16/b',
    );
    expect(articleLink({ slug: 'c', inCurrentEdition: false, editionDate: null })).toBeNull();
  });

  it('formatea la fecha de edición sin desplazarla por la zona horaria', () => {
    expect(longDate('2026-12-14')).toBe('14 de diciembre de 2026');
    expect(longDate('2027-01-01')).toBe('1 de enero de 2027');
  });

  it('redondea los minutos de lectura hacia arriba, con un mínimo de uno', () => {
    expect(readingMinutes(0)).toBe(1);
    expect(readingMinutes(61)).toBe(2);
  });
});
