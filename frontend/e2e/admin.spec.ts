// Mesa de redacción (M7) con la API simulada de `admin-fake.ts`: revisión → verificación → aprobación
// → preparación → publicación, nota obligatoria al rechazar, conflicto de ajustes y accesibilidad.
import { AdminFake, TODAY } from './admin-fake';
import {
  allowFailedRequests,
  expect,
  expectNoHorizontalScroll,
  expectNoSeriousViolations,
  test,
} from './support';

test('un editor revisa, verifica, aprueba, prepara y publica la edición de hoy', async ({
  page,
  context,
  consoleErrors,
}) => {
  const fake = new AdminFake();
  await fake.install(context);
  allowFailedRequests(consoleErrors, 422);

  await page.goto('/admin');
  await expect(page.getByRole('heading', { name: 'Resumen', level: 1 })).toBeVisible();
  await expect(page.getByRole('list', { name: 'Avisos' })).toContainText(
    '2 artículo(s) esperan revisión.',
  );
  await expect(page.getByRole('link', { name: 'Redacción' })).toBeVisible();
  await expectNoSeriousViolations(page);

  // Cola de revisión.
  await page
    .getByRole('navigation', { name: 'Redacción' })
    .getByRole('link', { name: 'Artículos' })
    .click();
  const queue = page.getByRole('table');
  await expect(queue.getByRole('row')).toHaveCount(3);
  await expect(queue.getByRole('row', { name: /Cómo se mide un terremoto/ })).toContainText(
    '1 sin respaldo',
  );

  // Primer artículo: aprobar con confirmación.
  await queue.getByRole('link', { name: 'El acueducto que no necesita argamasa' }).click();
  await expect(
    page.getByRole('heading', { name: 'El acueducto que no necesita argamasa', level: 1 }),
  ).toBeVisible();
  await expectNoSeriousViolations(page);
  await page.getByRole('button', { name: 'Aprobar' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  await dialog.getByRole('button', { name: 'Confirmar' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Hecho: aprobar.' })).toBeVisible();
  await expect(page.getByText('Aprobado', { exact: true })).toBeVisible();

  // Segundo: la puerta lo bloquea hasta verificar la afirmación clave.
  await page.goto('/admin/articulos/a-2');
  await expect(page.getByRole('list', { name: 'Impide aprobar' })).toContainText('sin respaldo');
  await page.getByRole('button', { name: 'Aprobar' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Confirmar' }).click();
  await expect(
    page.getByRole('status').filter({ hasText: 'sin respaldo verificado' }),
  ).toBeVisible();

  await page.getByRole('button', { name: 'Verificar' }).click();
  await page.getByLabel('Fuente consultada').selectOption('i-1');
  await page.getByLabel('Cita literal del extracto (opcional)').fill('167 arcos');
  await page.getByLabel('Cómo lo has comprobado').fill('Leído en el extracto de la fuente');
  await page.getByRole('button', { name: 'Registrar verificación' }).click();
  await expect(
    page.getByRole('status').filter({ hasText: 'Afirmación C1 verificada.' }),
  ).toBeVisible();
  await expect(page.getByRole('list', { name: 'Impide aprobar' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Aprobar' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Confirmar' }).click();
  await expect(page.getByText('Aprobado', { exact: true })).toBeVisible();

  // Edición de hoy: preparar y publicar.
  await page
    .getByRole('navigation', { name: 'Redacción' })
    .getByRole('link', { name: 'Ediciones' })
    .click();
  await page.getByRole('link', { name: 'Edición de hoy' }).click();
  await expect(page).toHaveURL(new RegExp(`/admin/ediciones/${TODAY}$`));
  await expect(page.getByText('Todavía no hay edición para este día.')).toBeVisible();
  await page.getByRole('button', { name: 'Preparar automáticamente' }).click();
  await expect(page.getByRole('status').filter({ hasText: '3 piezas' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Por qué esta selección' })).toBeVisible();
  await expectNoSeriousViolations(page);

  // Tres piezas: edición reducida, hay que confirmarlo.
  const publish = page.getByRole('button', { name: 'Publicar ahora' });
  await expect(publish).toBeDisabled();
  await page.getByLabel('Publicar como edición reducida').check();
  await publish.click();
  await expect(page.getByRole('status').filter({ hasText: 'Edición publicada.' })).toBeVisible();
  await expect(page.getByText('Publicada', { exact: true })).toBeVisible();

  expect(fake.decisions.map((d) => `${d.id}:${d.decision}`)).toEqual([
    'a-1:approve',
    'a-2:approve',
    'a-2:approve',
  ]);
});

test('rechazar exige una nota', async ({ page, context }) => {
  const fake = new AdminFake();
  await fake.install(context);

  await page.goto('/admin/articulos/a-1');
  await page.getByRole('button', { name: 'Rechazar' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', { name: 'Confirmar' }).click();
  await expect(dialog).toBeVisible();
  expect(fake.decisions).toEqual([]);

  await dialog.getByLabel('Nota (obligatoria)').fill('Enfoque engañoso');
  await dialog.getByRole('button', { name: 'Confirmar' }).click();
  await expect(page.getByText('Rechazado', { exact: true })).toBeVisible();
  expect(fake.decisions).toEqual([{ id: 'a-1', decision: 'reject', notes: 'Enfoque engañoso' }]);
});

test('ajustes: un guardado sobre una versión vieja ofrece recargar', async ({
  page,
  context,
  consoleErrors,
}) => {
  const fake = new AdminFake(['Reader', 'Admin']);
  fake.settingsConflict = true;
  await fake.install(context);
  allowFailedRequests(consoleErrors, 409);

  await page.goto('/admin/ajustes');
  await page.getByLabel('Máximo de piezas').fill('5');
  await page.getByRole('button', { name: 'Guardar ajustes' }).click();
  await expect(
    page.getByRole('status').filter({ hasText: 'Otra persona ha cambiado los ajustes' }),
  ).toBeVisible();

  fake.settingsConflict = false;
  await page.getByRole('button', { name: 'Recargar' }).click();
  // La recarga es asíncrona y restablece el formulario al llegar: escribir antes se perdería.
  await expect(
    page.getByRole('status').filter({ hasText: 'Otra persona ha cambiado los ajustes' }),
  ).toBeHidden();
  await page.getByLabel('Máximo de piezas').fill('5');
  await page.getByRole('button', { name: 'Guardar ajustes' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'versión 1' })).toBeVisible();
  await expectNoSeriousViolations(page);
});

test('un editor no ve ajustes, usuarios ni fuentes', async ({ page, context }) => {
  await new AdminFake().install(context);

  await page.goto('/admin');
  const nav = page.getByRole('navigation', { name: 'Redacción' });
  await expect(nav.getByRole('link', { name: 'Artículos' })).toBeVisible();
  for (const name of ['Ajustes', 'Usuarios', 'Fuentes']) {
    await expect(nav.getByRole('link', { name })).toHaveCount(0);
  }
});

test('sin verificación en dos pasos, la mesa lleva al perfil para activarla', async ({
  page,
  context,
}) => {
  const fake = new AdminFake(['Reader', 'Editor'], false);
  await fake.install(context);
  await context.route('**/api/v1/me', (r) =>
    r.fulfill({
      json: {
        id: 'u-editor',
        email: 'editora@example.com',
        displayName: 'Editora',
        roles: ['Reader', 'Editor'],
        timeZone: 'Europe/Madrid',
        pendingTimeZone: null,
        pendingTimeZoneEffectiveAt: null,
        timeZoneChangeAvailableAt: null,
        createdAt: '2026-12-01T10:00:00Z',
      },
    }),
  );
  await context.route('**/api/v1/me/preferences', (r) =>
    r.fulfill({
      json: {
        theme: 'system',
        fontScalePercent: 100,
        reducedMotion: false,
        preferredCategoryIds: [],
      },
    }),
  );

  await page.goto('/admin');
  await expect(page).toHaveURL(/\/perfil\?verificacion=requerida#verificacion$/);
  await expect(page.getByRole('alert')).toContainText(
    'Para entrar en la mesa de redacción necesitas la verificación en dos pasos.',
  );
  await expect(
    page.getByRole('button', { name: 'Configurar la verificación en dos pasos' }),
  ).toBeVisible();
});
