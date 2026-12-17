// Presupuesto de rendimiento (docs/UX_UI.md §7, M8): JS inicial de la zona privada ≤ 200 kB gzip y
// LCP < 2,5 s en 4G. Red emulada por CDP con el perfil «Slow 4G» de Lighthouse (150 ms de RTT,
// 1,6 Mbit/s de bajada) y CPU 4× más lenta. La API está simulada por ruta (respuesta inmediata):
// se mide lo que depende del frontend; la latencia del backend se suma aparte en producción.
import { BrowserContext, Page } from '@playwright/test';

import { ReadingFake } from './reading-fake';
import { expect, test } from './support';

const JS_BUDGET_BYTES = 200 * 1024;
const LCP_BUDGET_MS = 2500;

test.describe.configure({ mode: 'serial' });

async function throttle(page: Page, context: BrowserContext) {
  const cdp = await context.newCDPSession(page);
  await cdp.send('Network.enable');
  await cdp.send('Network.emulateNetworkConditions', {
    offline: false,
    latency: 150,
    downloadThroughput: (1.6 * 1024 * 1024) / 8,
    uploadThroughput: (750 * 1024) / 8,
  });
  await cdp.send('Emulation.setCPUThrottlingRate', { rate: 4 });
}

/** Último candidato a LCP tras la carga (sin interacción del usuario, que lo congelaría). */
async function largestContentfulPaint(page: Page): Promise<number> {
  return page.evaluate(
    () =>
      new Promise<number>((resolve) => {
        let last = 0;
        new PerformanceObserver((list) => {
          for (const entry of list.getEntries()) last = entry.startTime;
        }).observe({ type: 'largest-contentful-paint', buffered: true });
        setTimeout(() => resolve(last), 1500);
      }),
  );
}

for (const { path, heading } of [
  { path: '/', heading: null },
  { path: '/hoy', heading: 'Lo que cabe en diez minutos' },
  { path: '/hoy/pieza-1', heading: 'Titular de la pieza 1' },
]) {
  test(`LCP de ${path} en 4G lento con CPU 4× < 2,5 s`, async ({ page, context }) => {
    await new ReadingFake().install(context);
    await throttle(page, context);
    await page.goto(path, { waitUntil: 'load' });
    if (heading) await expect(page.getByRole('heading', { level: 1 })).toHaveText(heading);
    const lcp = await largestContentfulPaint(page);
    test.info().annotations.push({ type: 'LCP (ms)', description: String(Math.round(lcp)) });
    expect(lcp).toBeGreaterThan(0);
    expect(lcp).toBeLessThan(LCP_BUDGET_MS);
  });
}

test('el JS que carga /hoy cabe en 200 kB gzip', async ({ page, context }) => {
  await new ReadingFake().install(context);
  const scripts: Promise<number>[] = [];
  page.on('requestfinished', (request) => {
    if (request.resourceType() === 'script')
      scripts.push(request.sizes().then((s) => s.responseBodySize));
  });
  await page.goto('/hoy', { waitUntil: 'networkidle' });
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  const sizes = await Promise.all(scripts);
  const total = sizes.reduce((sum, size) => sum + size, 0);
  test.info().annotations.push({ type: 'JS gzip (bytes)', description: String(total) });
  expect(sizes.length).toBeGreaterThan(0);
  expect(total).toBeLessThanOrEqual(JS_BUDGET_BYTES);
});
