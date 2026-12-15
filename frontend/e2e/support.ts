// Utilidades comunes de las pruebas E2E de interfaz (API simulada).
import AxeBuilder from '@axe-core/playwright';
import { Page, expect, test as base } from '@playwright/test';

export { expect };

/** Cada prueba falla si la página registra errores en consola (incluidas violaciones de CSP). */
const allowedStatuses = new WeakMap<string[], Set<number>>();

export const test = base.extend<{ consoleErrors: string[] }>({
  consoleErrors: [
    async ({ page }, use) => {
      const errors: string[] = [];
      page.on('console', (msg) => {
        if (msg.type() === 'error') errors.push(msg.text());
      });
      page.on('pageerror', (err) => errors.push(err.message));
      await use(errors);
      const allowed = allowedStatuses.get(errors) ?? new Set<number>();
      for (const status of allowed) {
        expect(
          errors.some((e) => isFailedRequest(e, status)),
          `se esperaba un ${status}`,
        ).toBe(true);
      }
      expect(
        errors.filter((e) => ![...allowed].some((status) => isFailedRequest(e, status))),
      ).toEqual([]);
    },
    { auto: true },
  ],
});

function isFailedRequest(message: string, status: number): boolean {
  return message.startsWith('Failed to load resource') && message.includes(`status of ${status}`);
}

/**
 * Las respuestas HTTP de error que la prueba provoca a propósito aparecen en consola como
 * «Failed to load resource … status of N». Se permiten solo esas, y se exige que hayan ocurrido.
 */
export function allowFailedRequests(consoleErrors: string[], status: number): void {
  const allowed = allowedStatuses.get(consoleErrors) ?? new Set<number>();
  allowed.add(status);
  allowedStatuses.set(consoleErrors, allowed);
}

export const CATEGORIES = [
  {
    id: '1',
    slug: 'historia',
    name: 'Historia y civilizaciones',
    description: 'Pueblos, imperios y momentos que explican el presente.',
    sortOrder: 3,
    accentToken: 'cat-historia',
  },
  {
    id: '2',
    slug: 'ciencia',
    name: 'Ciencia y descubrimientos',
    description: 'Hallazgos, experimentos y las preguntas que siguen abiertas.',
    sortOrder: 5,
    accentToken: 'cat-ciencia',
  },
  {
    id: '3',
    slug: 'curiosidades',
    name: 'Curiosidades y conocimientos generales',
    description: 'Lo sorprendente y lo inesperado.',
    sortOrder: 12,
    accentToken: 'cat-curiosidades',
  },
];

export const WIDTHS = [360, 768, 1280, 1920] as const;
/** API simulada mínima: categorías y una sesión inexistente (refresh sin cookie → 204). */
export async function mockApi(page: Page) {
  await page.route('**/api/v1/categories', (route) => route.fulfill({ json: CATEGORIES }));
  await page.route('**/api/v1/auth/refresh', (route) => route.fulfill({ status: 204 }));
}

export async function expectNoSeriousViolations(page: Page) {
  const results = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
    .analyze();
  const serious = results.violations.filter(
    (v) => v.impact === 'serious' || v.impact === 'critical',
  );
  expect(
    serious.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`),
  ).toEqual([]);
}

export async function expectNoHorizontalScroll(page: Page) {
  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
  );
  expect(overflow).toBeLessThanOrEqual(0);
}
