// Lectura de la edición: consumo, pausa, segunda pestaña y agotamiento, con el reloj controlado
// (`clock`) y la API simulada de `reading-fake.ts`. El servidor real se prueba en integración.
import { BrowserContext, Page } from '@playwright/test';

import { ReadingFake } from './reading-fake';
import { expect, expectNoHorizontalScroll, expectNoSeriousViolations, test } from './support';

const START = new Date('2026-12-15T10:00:00Z');

async function setup(context: BrowserContext) {
  const fake = new ReadingFake();
  await fake.install(context);
  await context.clock.install({ time: START });
  return fake;
}

/** Avanza el reloj en pasos de un segundo con interacción del lector (sigue «activo»). */
async function read(page: Page, seconds: number) {
  for (let i = 0; i < seconds; i++) {
    await page.mouse.move(100 + (i % 50), 200);
    await page.clock.runFor(1000);
  }
}

/**
 * Avanza el reloj segundo a segundo sin interacción. A saltos grandes, los ticks se disparan en
 * milisegundos reales con un latido aún en vuelo y el cliente (que no apila latidos) los omite.
 */
async function idle(page: Page, seconds: number) {
  for (let i = 0; i < seconds; i++) await page.clock.runFor(1000);
}

async function setVisibility(page: Page, state: 'hidden' | 'visible') {
  await page.evaluate((value) => {
    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => value });
    document.dispatchEvent(new Event('visibilitychange'));
  }, state);
}

async function openLead(page: Page) {
  await page.goto('/hoy');
  await page.getByRole('link', { name: 'Titular de la pieza 1' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Titular de la pieza 1');
}

test('portada: misma edición, filtro de vista y enlace al artículo', async ({ page, context }) => {
  await setup(context);
  await page.goto('/hoy');
  await expect(page.getByText('Edición nº 12')).toBeVisible();
  await expect(page.getByRole('link', { name: /Titular de la pieza/ })).toHaveCount(4);
  await expect(
    page.getByRole('navigation', { name: 'Principal' }).getByRole('link', { name: 'Hoy' }),
  ).toHaveAttribute('aria-current', 'page');

  await page.getByRole('button', { name: 'Ciencia y descubrimientos' }).click();
  await expect(page.getByRole('link', { name: /Titular de la pieza/ })).toHaveCount(1);
  await page.getByRole('button', { name: 'Todo' }).click();
  await expect(page.getByRole('link', { name: /Titular de la pieza/ })).toHaveCount(4);
});

test('consumo: late cada 15 s mientras se lee y la cabecera refleja el servidor', async ({
  page,
  context,
}) => {
  const fake = await setup(context);
  await openLead(page);
  await expect.poll(() => fake.opened.length).toBe(1);
  const [session] = fake.opened;

  // El cuerpo se pinta sin HTML inyectado: negrita y cursiva como elementos.
  await expect(page.locator('.body strong').first()).toHaveText('un dato');
  await expect(page.getByRole('link', { name: /Ficha del objeto/ })).toHaveAttribute(
    'href',
    'https://www.britishmuseum.org/',
  );

  await read(page, 46);
  await expect.poll(() => fake.beatsOf(session).length).toBe(3);
  expect(fake.beatsOf(session).map((b) => b.sequence)).toEqual([1, 2, 3]);
  await expect(page.getByTestId('reading-timer')).toHaveAttribute('aria-label', /^9 min/);
  await expect(page.getByTestId('reading-timer')).toHaveAttribute('role', 'timer');
});

test('pausa: oculta, sin foco o inactiva no late; al volver late enseguida', async ({
  page,
  context,
}) => {
  const fake = await setup(context);
  await openLead(page);
  await expect.poll(() => fake.opened.length).toBe(1);
  const [session] = fake.opened;
  await read(page, 16);
  await expect.poll(() => fake.beatsOf(session).length).toBe(1);

  // Pestaña oculta: pausa y ningún latido.
  await setVisibility(page, 'hidden');
  await page.clock.runFor(2000);
  await expect.poll(() => fake.pauses.length).toBe(1);
  await page.clock.runFor(60_000);
  expect(fake.beatsOf(session)).toHaveLength(1);

  // Vuelve: latido inmediato, sin esperar al intervalo.
  await setVisibility(page, 'visible');
  await page.clock.runFor(1000);
  await expect.poll(() => fake.beatsOf(session).length).toBe(2);

  // Ventana sin foco: pausa.
  await page.evaluate(() => window.dispatchEvent(new Event('blur')));
  await page.clock.runFor(2000);
  await expect.poll(() => fake.pauses.length).toBe(2);
  await page.clock.runFor(30_000);
  expect(fake.beatsOf(session)).toHaveLength(2);
  await page.evaluate(() => window.dispatchEvent(new Event('focus')));
  await page.clock.runFor(1000);
  await expect.poll(() => fake.beatsOf(session).length).toBe(3);

  // Sin interacción durante 60 s: pausa; un movimiento reanuda.
  // Mientras sigue activo late a +15, +30 y +45 s; se espera a que lleguen los tres (bajo carga
  // el último puede seguir en vuelo cuando ya se ha registrado la pausa).
  await idle(page, 61);
  await expect.poll(() => fake.pauses.length).toBe(3);
  await expect.poll(() => fake.beatsOf(session).length).toBe(6);
  await page.clock.runFor(30_000);
  expect(fake.beatsOf(session)).toHaveLength(6);
  await page.mouse.move(300, 300);
  await page.clock.runFor(1000);
  await expect.poll(() => fake.beatsOf(session).length).toBe(7);
  await expect(page.getByTestId('reading-timer')).toBeVisible();
});

test('segunda pestaña: no descuenta hasta «Leer aquí», que toma el relevo', async ({
  page,
  context,
}) => {
  const fake = await setup(context);
  await openLead(page);
  await expect.poll(() => fake.opened.length).toBe(1);
  await read(page, 16);

  const second = await context.newPage();
  await second.goto('/hoy/pieza-2');
  await expect(second.getByTestId('elsewhere-band')).toContainText('Estás leyendo en otro lugar');
  const [first, other] = fake.opened;

  await second.getByRole('button', { name: 'Leer aquí' }).click();
  await expect.poll(() => fake.beatsOf(other).some((b) => b.takeOver)).toBe(true);
  await expect(second.getByTestId('elsewhere-band')).toHaveCount(0);
  // El reloj del navegador también avanza solo: se comprueba el relevo, no un saldo exacto.
  expect(fake.active).toBe(other);

  // La primera pestaña, al latir, descubre que lee en otro lugar y deja de descontar.
  await read(page, 16);
  await expect(page.getByTestId('elsewhere-band')).toBeVisible();
  expect(fake.active).toBe(other);
  expect(fake.beatsOf(first).length).toBeGreaterThan(1);
  await second.close();
});

test('agotamiento: lleva al cierre y la edición queda cerrada hasta el reinicio', async ({
  page,
  context,
}) => {
  const fake = await setup(context);
  fake.remaining = 30;
  await openLead(page);
  await read(page, 31);
  await expect(page).toHaveURL(/\/cierre$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(
    'Has completado tu edición de hoy',
  );
  await expect(page.getByTestId('next-reset')).toContainText('se renuevan');
  await expect(page.getByText('Un dato clave.')).toBeVisible();
  await expect(page.getByTestId('reading-timer')).toContainText('Completado');

  await page.goto('/hoy');
  await expect(page).toHaveURL(/\/cierre$/);
  await page.goto('/hoy/pieza-2');
  await expect(page).toHaveURL(/\/cierre$/);
});

for (const width of [360, 1280] as const) {
  for (const theme of ['light', 'dark'] as const) {
    test(`páginas de lectura a ${width}px (${theme}) accesibles y sin desbordar`, async ({
      page,
      context,
    }) => {
      const fake = await setup(context);
      await page.setViewportSize({ width, height: 900 });
      await page.emulateMedia({ colorScheme: theme });
      for (const path of ['/hoy', '/hoy/pieza-1', '/biblioteca']) {
        await page.goto(path);
        await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
        await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', 'noindex');
        await expectNoHorizontalScroll(page);
        await expectNoSeriousViolations(page);
      }
      fake.remaining = 0;
      await page.goto('/cierre');
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
      await expectNoHorizontalScroll(page);
      await expectNoSeriousViolations(page);
    });
  }
}
