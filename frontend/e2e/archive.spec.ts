// Archivo, búsqueda, guardados y cuestionario (M8) con la API simulada de `reading-fake.ts`. Las
// reglas reales (presupuesto compartido, sin límite, búsqueda por raíz y sin tildes) se prueban en
// integración; aquí, lo que el lector ve y lo que el cliente pide.
import { BrowserContext } from '@playwright/test';

import { AdminFake } from './admin-fake';
import { ARCHIVE_DATE, ReadingFake } from './reading-fake';
import { allowFailedRequests, expect, expectNoSeriousViolations, test } from './support';

async function setup(context: BrowserContext) {
  const fake = new ReadingFake();
  await fake.install(context);
  await context.clock.install({ time: new Date('2026-12-15T10:00:00Z') });
  return fake;
}

test('archivo con el presupuesto compartido: la lectura abre sesión y descuenta', async ({
  page,
  context,
}) => {
  const fake = await setup(context);
  await page.goto('/hoy');
  await page
    .getByRole('navigation', { name: 'Principal' })
    .getByRole('link', { name: 'Archivo' })
    .click();

  await expect(page.getByRole('heading', { level: 1 })).toHaveText('El archivo');
  await expect(page.getByTestId('archive-policy')).toHaveText(
    'Leerlas descuenta de tus diez minutos de hoy.',
  );
  await page.getByRole('link', { name: 'Lo que pasó ayer' }).click();

  await expect(page).toHaveURL(`/archivo/${ARCHIVE_DATE}`);
  await expect(page.getByText('Edición nº 11')).toBeVisible();
  await expect(
    page.getByText('leer el archivo descuenta de tus diez minutos de hoy'),
  ).toBeVisible();
  await page.getByRole('link', { name: 'El acueducto de Segovia sigue en pie' }).click();

  await expect(page).toHaveURL(`/archivo/${ARCHIVE_DATE}/pieza-11`);
  await expect(page.getByTestId('archive-note')).toHaveText(
    'Del archivo. Leerlo descuenta de tus diez minutos de hoy.',
  );
  await expect.poll(() => fake.opened.length).toBe(1);
  await expect(
    page.getByRole('link', { name: '← Edición del 14 de diciembre de 2026' }),
  ).toBeVisible();

  // La siguiente pieza sigue dentro de la misma edición del archivo.
  await page.getByRole('navigation', { name: 'Siguiente pieza' }).getByRole('link').click();
  await expect(page).toHaveURL(`/archivo/${ARCHIVE_DATE}/pieza-12`);
  await expectNoSeriousViolations(page);
});

test('con los diez minutos agotados, el archivo compartido lleva al cierre', async ({
  page,
  context,
  consoleErrors,
}) => {
  const fake = await setup(context);
  allowFailedRequests(consoleErrors, 403);
  fake.remaining = 0;
  await page.goto(`/archivo/${ARCHIVE_DATE}/pieza-11`);
  await expect(page).toHaveURL('/cierre');
  expect(fake.opened).toEqual([]);
});

test('archivo sin límite: sin sesión ni reloj, y el cuestionario se puede contestar', async ({
  page,
  context,
}) => {
  const fake = await setup(context);
  fake.archivePolicy = 'unlimited';
  fake.remaining = 0;

  await page.goto('/archivo');
  await expect(page.getByTestId('archive-policy')).toHaveText('Se leen sin límite de tiempo.');
  await page.goto(`/archivo/${ARCHIVE_DATE}/pieza-12`);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(
    'La energía de fusión en diez preguntas',
  );
  await expect(page.getByTestId('archive-note')).toHaveText(
    'Del archivo. Se lee sin límite de tiempo.',
  );

  await page.locator('summary', { hasText: '¿Qué afirma la pieza?' }).click();
  await page.getByLabel('Otra cosa').check();
  await page.getByRole('button', { name: 'Comprobar' }).click();
  await expect(page.getByText('Bien. La pieza lo explica en su segundo párrafo.')).toBeVisible();
  await page.clock.runFor(60_000);
  expect(fake.opened).toEqual([]);
  expect(fake.beats).toEqual([]);
});

test('el archivo pagina por fecha y una fecha desconocida no rompe', async ({
  page,
  context,
  consoleErrors,
}) => {
  const fake = await setup(context);
  fake.extraArchivePages = 2;
  allowFailedRequests(consoleErrors, 404);

  await page.goto('/archivo');
  await expect(
    page.getByRole('list', { name: 'Ediciones anteriores' }).getByRole('listitem'),
  ).toHaveCount(1);
  await page.getByRole('button', { name: 'Ediciones anteriores' }).click();
  await expect(
    page.getByRole('list', { name: 'Ediciones anteriores' }).getByRole('listitem'),
  ).toHaveCount(3);
  await expect(page.getByRole('button', { name: 'Ediciones anteriores' })).toHaveCount(0);

  await page.goto('/archivo/2001-01-01');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(
    'Esa edición no está en el archivo',
  );
});

test('guardados: guardar desde el artículo y volver desde la biblioteca, también al archivo', async ({
  page,
  context,
}) => {
  const fake = await setup(context);
  await page.goto('/hoy/pieza-2');
  const save = page.getByRole('button', { name: 'Guardar' });
  await save.click();
  await expect(page.getByRole('button', { name: 'Guardado' })).toHaveAttribute(
    'aria-pressed',
    'true',
  );
  await page.goto(`/archivo/${ARCHIVE_DATE}/pieza-11`);
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('button', { name: 'Guardado' })).toBeVisible();
  expect([...fake.saved.keys()]).toEqual(['a-2', 'a-11']);

  await page.goto('/biblioteca');
  await page.getByRole('tab', { name: 'Guardados' }).click();
  const panel = page.getByRole('tabpanel');
  await expect(panel.getByRole('listitem')).toHaveCount(2);
  await expect(panel.getByRole('listitem').first()).toContainText(
    'edición del 14 de diciembre de 2026',
  );
  await panel.getByRole('link', { name: 'El acueducto de Segovia sigue en pie' }).click();
  await expect(page).toHaveURL(`/archivo/${ARCHIVE_DATE}/pieza-11`);

  // Quitar de guardados.
  await page.getByRole('button', { name: 'Guardado' }).click();
  await expect(page.getByRole('button', { name: 'Guardar' })).toBeVisible();
  expect([...fake.saved.keys()]).toEqual(['a-2']);
});

test('cuestionario: solo cuenta la primera respuesta y se recuerda', async ({ page, context }) => {
  const fake = await setup(context);
  await page.goto('/hoy/pieza-1');
  await page.locator('summary', { hasText: '¿Qué afirma la pieza?' }).click();
  const check = page.getByRole('button', { name: 'Comprobar' });
  await expect(check).toBeDisabled();
  await page.getByLabel('Ninguna').check();
  await check.click();
  await expect(
    page.getByText('No exactamente. La pieza lo explica en su segundo párrafo.'),
  ).toBeVisible();
  await expect(page.getByRole('listitem').filter({ hasText: 'Otra cosa' })).toContainText(
    'Correcta',
  );
  await expect(page.getByRole('listitem').filter({ hasText: 'Ninguna' })).toContainText(
    'Tu respuesta',
  );

  await page.reload();
  await expect(page.getByText('No exactamente.')).toBeVisible();
  expect(fake.answers.get('q-a-1')).toBe(2);
  await expectNoSeriousViolations(page);
});

test('búsqueda: sin tildes, por sección, con la consulta en la URL', async ({ page, context }) => {
  const fake = await setup(context);
  await page.goto('/hoy');
  await page
    .getByRole('navigation', { name: 'Principal' })
    .getByRole('link', { name: 'Buscar' })
    .click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Buscar');

  const box = page.getByLabel('Qué quieres encontrar');
  await box.fill('a');
  await box.press('Enter');
  await expect(page.getByText('Escribe al menos 2 letras.')).toBeVisible();
  expect(fake.searches).toEqual([]);

  await box.fill('energia fusion');
  await page.getByRole('button', { name: 'Buscar' }).click();
  await expect(page).toHaveURL(/\/buscar\?q=energia%20fusion$/);
  await expect(page.getByTestId('search-count')).toHaveText('1 resultado para «energia fusion»');
  const result = page.getByRole('link', { name: 'La energía de fusión en diez preguntas' });
  await expect(result).toHaveAttribute('href', `/archivo/${ARCHIVE_DATE}/pieza-12`);
  await expect(page.getByText('edición del 14 de diciembre de 2026')).toBeVisible();

  await box.fill('titular pieza');
  await page.getByLabel('Sección').selectOption({ label: 'Ciencia y descubrimientos' });
  await page.getByRole('button', { name: 'Buscar' }).click();
  await expect(page.getByTestId('search-count')).toHaveText('1 resultado para «titular pieza»');
  await expect(page.getByRole('link', { name: 'Titular de la pieza 2' })).toHaveAttribute(
    'href',
    '/hoy/pieza-2',
  );
  await expect(page.getByText('en la edición de hoy')).toBeVisible();

  // Atrás devuelve la búsqueda anterior desde la URL.
  await page.goBack();
  await expect(page.getByTestId('search-count')).toHaveText('1 resultado para «energia fusion»');
  await expect(box).toHaveValue('energia fusion');

  await box.fill('nada que ver');
  await box.press('Enter');
  await expect(page.getByText('Nada publicado coincide con «nada que ver».')).toBeVisible();
  await expectNoSeriousViolations(page);
});

test('un admin ejecuta a mano un job desde «Ejecuciones»', async ({ page, context }) => {
  const fake = new AdminFake(['Reader', 'Admin']);
  await fake.install(context);
  await page.goto('/admin/ejecuciones');
  const run = page.getByRole('button', { name: 'Ejecutar ahora' });
  await expect(run).toBeDisabled();
  await page.getByLabel('Job').selectOption('publish-edition');
  await run.click();
  await expect(page.getByTestId('trigger-message')).toContainText(
    'Ejecución de publish-edition encolada',
  );
  expect(fake.triggered).toEqual(['publish-edition']);
  await page.getByRole('button', { name: 'Actualizar' }).click();
  await expect(page.getByRole('row', { name: /publish-edition/ })).toContainText('succeeded');
  await expectNoSeriousViolations(page);
});

test('un editor ve las ejecuciones pero no puede lanzarlas', async ({ page, context }) => {
  await new AdminFake(['Reader', 'Editor']).install(context);
  await page.goto('/admin/ejecuciones');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Ejecuciones');
  await expect(page.getByRole('button', { name: 'Ejecutar ahora' })).toHaveCount(0);
});

test('ajustes: la política del archivo se elige y se guarda', async ({ page, context }) => {
  await new AdminFake(['Reader', 'Admin']).install(context);
  await page.goto('/admin/ajustes');
  const policy = page.getByLabel('Lectura del archivo');
  await expect(policy).toHaveValue('sharedDailyBudget');
  const saved = page.waitForRequest(
    (r) => r.url().endsWith('/api/v1/admin/settings') && r.method() === 'PUT',
  );
  await policy.selectOption('unlimited');
  await page.getByRole('button', { name: 'Guardar ajustes' }).click();
  const body = (await saved).postDataJSON() as { values: { archive: { readingPolicy: string } } };
  expect(body.values.archive.readingPolicy).toBe('unlimited');
});
