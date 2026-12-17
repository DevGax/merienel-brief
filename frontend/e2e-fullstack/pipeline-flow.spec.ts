import { Page, expect, test } from '@playwright/test';

import { totp } from './totp';

/**
 * Flujo 13 (docs/TESTING.md §3): generación y publicación automática con jobs disparados a mano y el
 * proveedor de IA guionizado del Worker (deploy/docker-compose.e2e.yml). La semilla deja la edición de
 * demostración publicada con fecha de ayer y cuatro efemérides propuestas para hoy. Un Admin ajusta la
 * aprobación automática, lanza triaje → generación → evaluación → publicación desde «Ejecuciones», y
 * la edición nueva aparece en /hoy mientras la de ayer pasa al archivo. Necesita un stack recién creado.
 */
const ADMIN_EMAIL = process.env['E2E_ADMIN_EMAIL'];
const ADMIN_PASSWORD = process.env['E2E_ADMIN_PASSWORD'];
const TOPICS = [
  'La imprenta de Gutenberg',
  'El primer vuelo de los hermanos Wright',
  'El descubrimiento de la penicilina',
  'La primera vuelta al mundo',
];

/** Lanza un job y espera a que su ejecución manual termine con éxito (la hace un Worker). */
async function runJob(page: Page, job: string) {
  await page.getByLabel('Job').selectOption(job);
  // Hasta que el Worker registra el job en Quartz, la API responde 503 scheduler-not-ready.
  await expect(async () => {
    await page.getByRole('button', { name: 'Ejecutar ahora' }).click();
    await expect(page.getByTestId('trigger-message')).toContainText('encolada', { timeout: 2_000 });
  }).toPass({ timeout: 60_000 });
  const row = page.getByRole('row').filter({ hasText: 'manual' }).first();
  await expect(async () => {
    await page.getByRole('button', { name: 'Actualizar' }).click();
    await expect(row).toContainText(/succeeded|failed|skipped|partiallySucceeded/, {
      timeout: 2_000,
    });
  }).toPass({ timeout: 90_000 });
  await expect(row, `${job}: ${await row.innerText()}`).toContainText('succeeded');
}

test('la IA guionizada genera, evalúa y publica la edición de hoy; la de ayer pasa al archivo', async ({
  page,
}) => {
  test.skip(!ADMIN_EMAIL || !ADMIN_PASSWORD, 'Faltan E2E_ADMIN_EMAIL y E2E_ADMIN_PASSWORD.');
  test.setTimeout(6 * 60_000);

  await page.goto('/entrar?volver=%2Fadmin%2Fajustes');
  await page.getByLabel('Correo electrónico').fill(ADMIN_EMAIL!);
  await page.getByLabel('Contraseña', { exact: true }).fill(ADMIN_PASSWORD!);
  await page.getByRole('button', { name: 'Entrar' }).click();

  // La mesa exige verificación en dos pasos (ADR-035): el Admin sembrado la activa desde su perfil.
  await expect(page).toHaveURL(/\/perfil\?verificacion=requerida/);
  await page.getByRole('button', { name: 'Configurar la verificación en dos pasos' }).click();
  const sharedKey = (await page.locator('p.key code').innerText()).trim();
  await page.getByLabel('Escribe el código de 6 dígitos que muestra la app').fill(totp(sharedKey));
  await page.getByRole('button', { name: 'Activar' }).click();
  await expect(
    page.getByRole('list', { name: 'Códigos de recuperación' }).getByRole('listitem'),
  ).toHaveCount(10);
  await page.getByRole('button', { name: 'Ya los he guardado' }).click();
  await page.goto('/admin/ajustes');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Ajustes');

  // La edición sembrada de ayer es la vigente antes de publicar.
  await page.goto('/hoy');
  const seededTitle = (await page.getByRole('heading', { level: 1 }).innerText()).trim();
  await page.goto('/admin/ajustes');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Ajustes');

  // Aprobación automática y cuatro efemérides por ejecución.
  await page.getByLabel('Aprobar automáticamente lo que supere el umbral').check();
  await page.getByLabel('Efemérides').fill('4');
  await page.getByRole('button', { name: 'Guardar ajustes' }).click();
  await expect(page.getByText(/Ajustes guardados/)).toBeVisible();

  await page.goto('/admin/ejecuciones');
  for (const job of ['triage', 'generate', 'evaluate', 'publish-edition']) await runJob(page, job);

  // La edición nueva, para todos los lectores (el Admin también es lector).
  await page.goto('/hoy');
  await expect(page.getByRole('heading', { level: 1 })).not.toHaveText(seededTitle);
  for (const topic of TOPICS) await expect(page.getByRole('link', { name: topic })).toBeVisible();
  await page.getByRole('link', { name: TOPICS[0] }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(TOPICS[0]);
  await expect(page.getByRole('heading', { level: 2, name: 'Fuentes' })).toBeVisible();

  // La de ayer, en el archivo.
  await page.goto('/archivo');
  await page.getByRole('link', { name: seededTitle }).click();
  await expect(page).toHaveURL(/\/archivo\/\d{4}-\d{2}-\d{2}$/);
  await expect(page.getByRole('region', { name: 'Pieza principal' })).toBeVisible();

  // Y la búsqueda encuentra la pieza recién publicada, sin tildes.
  await page.goto('/buscar?q=penicilina');
  await expect(page.getByRole('link', { name: TOPICS[2] })).toHaveAttribute('href', /^\/hoy\//);
});
