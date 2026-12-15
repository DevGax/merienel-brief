import {
  WIDTHS,
  expect,
  expectNoHorizontalScroll,
  expectNoSeriousViolations,
  mockApi,
  test,
} from './support';

const PAGES = [
  { path: '/', h1: 'Diez minutos al día.' },
  { path: '/concepto', h1: 'Una publicación con principio y final' },
  { path: '/privacidad', h1: 'Política de privacidad' },
  { path: '/terminos', h1: 'Términos de uso' },
] as const;

for (const width of WIDTHS) {
  test.describe(`${width}px`, () => {
    test.use({ viewport: { width, height: width < 768 ? 800 : 1000 } });

    for (const { path, h1 } of PAGES) {
      for (const theme of ['light', 'dark'] as const) {
        test(`${path} (${theme}) es accesible y no desborda`, async ({ page }) => {
          await mockApi(page);
          await page.emulateMedia({ colorScheme: theme });
          await page.goto(path);
          await expect(page.getByRole('heading', { level: 1 })).toContainText(h1);
          if (path === '/') {
            await page
              .getByRole('heading', { name: 'Lo que encontrarás cada día' })
              .scrollIntoViewIfNeeded();
            await expect(page.getByText('Historia y civilizaciones')).toBeVisible();
          }
          await page.evaluate(() => document.fonts.ready);
          await expectNoHorizontalScroll(page);
          await expectNoSeriousViolations(page);
          await page.screenshot({
            path: `test-results/screens/${width}${path === '/' ? '/inicio' : path}-${theme}.png`,
            fullPage: true,
          });
        });
      }
    }
  });
}

test('las rutas públicas llegan prerenderizadas (contenido sin ejecutar JavaScript)', async ({
  browser,
}) => {
  const context = await browser.newContext({ javaScriptEnabled: false });
  const page = await context.newPage();
  for (const { path, h1 } of PAGES) {
    await page.goto(path);
    await expect(page.getByRole('heading', { level: 1 })).toContainText(h1);
  }
  await context.close();
});

test('el título de cada página es específico', async ({ page }) => {
  await mockApi(page);
  await page.goto('/concepto');
  await expect(page).toHaveTitle('El concepto · MERIENEL BRIEF');
  await page.goto('/');
  await expect(page).toHaveTitle('MERIENEL BRIEF — Diez minutos al día');
});

test('el selector de tema persiste la elección sin destello al recargar', async ({
  page,
  consoleErrors,
}) => {
  await mockApi(page);
  await page.emulateMedia({ colorScheme: 'light' });
  await page.goto('/concepto');
  const toggle = page.getByRole('button', { name: /Tema:/ });
  await expect(toggle).toHaveAccessibleName(/automático/);
  await toggle.click();
  await toggle.click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');

  // Al recargar, theme-init.js aplica el tema antes de que arranque Angular.
  await page.route('**/main-*.js', (route) => route.abort());
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');

  // El único error admitido es el del bundle que esta prueba bloquea a propósito.
  expect(consoleErrors.every((e) => e.includes('net::ERR_FAILED'))).toBe(true);
  consoleErrors.length = 0;
});

test('el enlace para saltar al contenido lleva el foco al main', async ({ page }) => {
  await mockApi(page);
  await page.goto('/');
  await page.keyboard.press('Tab');
  const skip = page.getByRole('link', { name: 'Saltar al contenido' });
  await expect(skip).toBeFocused();
  await skip.press('Enter');
  await expect(page.locator('main#contenido')).toBeFocused();
});

test('una ruta desconocida muestra la página de no encontrado', async ({ page }) => {
  await page.goto('/no-existe');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(
    'Esta página no está en ninguna edición',
  );
});
