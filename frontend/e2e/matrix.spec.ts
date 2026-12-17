// Matriz de accesibilidad y diseño adaptable (M8): cada pantalla principal del lector y de la mesa,
// a 360/768/1280/1920 px y en claro y oscuro, sin infracciones graves de axe ni scroll horizontal.
// Las páginas públicas y de cuenta tienen su propia matriz (public-pages, account-pages).
import { Page } from '@playwright/test';

import { AdminFake } from './admin-fake';
import { ARCHIVE_DATE, ReadingFake } from './reading-fake';
import {
  WIDTHS,
  expect,
  expectNoHorizontalScroll,
  expectNoSeriousViolations,
  test,
} from './support';

const READER = [
  '/hoy',
  '/hoy/pieza-1',
  '/biblioteca',
  '/archivo',
  `/archivo/${ARCHIVE_DATE}`,
  `/archivo/${ARCHIVE_DATE}/pieza-11`,
  '/buscar?q=acueducto',
];

const DESK = [
  '/admin',
  '/admin/articulos',
  '/admin/articulos/a-2',
  '/admin/ediciones',
  '/admin/ejecuciones',
  '/admin/ia',
  '/admin/auditoria',
  '/admin/fuentes',
  '/admin/ajustes',
  '/admin/usuarios',
];

async function check(page: Page, path: string) {
  await page.goto(path);
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await expect(page.getByRole('status').filter({ hasText: /^Cargando/ })).toHaveCount(0);
  await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', 'noindex');
  await expectNoHorizontalScroll(page);
  await expectNoSeriousViolations(page);
}

for (const width of WIDTHS) {
  for (const theme of ['light', 'dark'] as const) {
    test.describe(`${width}px · ${theme}`, () => {
      test.use({ viewport: { width, height: 900 }, colorScheme: theme });

      for (const path of [...READER, '/cierre']) {
        test(path, async ({ page, context }) => {
          const fake = new ReadingFake();
          if (path === '/cierre') fake.remaining = 0;
          await fake.install(context);
          await context.clock.install({ time: new Date('2026-12-15T10:00:00Z') });
          await check(page, path);
        });
      }

      for (const path of DESK) {
        test(path, async ({ page, context }) => {
          await new AdminFake(['Reader', 'Admin']).install(context);
          await check(page, path);
        });
      }
    });
  }
}
