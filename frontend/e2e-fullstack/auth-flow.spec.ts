import { expect, test } from '@playwright/test';

import { linkFrom, waitForEmail } from './mailpit';

const PASSWORD = 'una frase larga y propia 2026';

test('registro → verificación por correo → acceso → sesión recuperada → salida', async ({
  page,
  request,
  context,
}) => {
  const email = `e2e.${Date.now()}@example.com`;
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => {
    if (m.type() === 'error') errors.push(m.text());
  });

  // Registro
  await page.goto('/registro');
  await page.getByLabel('Correo electrónico').fill(email);
  await page.getByLabel('Nombre').fill('Lectora E2E');
  await page.getByLabel('Contraseña', { exact: true }).fill(PASSWORD);
  await page.getByRole('button', { name: 'Crear cuenta' }).click();
  await expect(page.getByRole('status')).toContainText(email);

  // Verificación con el enlace real del correo
  const text = await waitForEmail(request, email, 'Confirma tu correo');
  await page.goto(linkFrom(text, '/verificar-email'));
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Correo confirmado');

  // Acceso
  await page.getByRole('link', { name: 'Entrar', exact: true }).last().click();
  await page.getByLabel('Correo electrónico').fill(email);
  await page.getByLabel('Contraseña', { exact: true }).fill(PASSWORD);
  await page.getByRole('button', { name: 'Entrar' }).click();

  // Tras entrar se llega a la edición del día (sembrada por el migrador en este stack de pruebas)
  await expect(page).toHaveURL(/\/hoy$/);
  await expect(page.getByText(/Edición nº \d+/)).toBeVisible();

  // Lectura real: abrir la pieza principal, leer y recibir un latido abonado por el servidor
  await page.getByRole('region', { name: 'Pieza principal' }).getByRole('link').click();
  await expect(page.getByRole('heading', { level: 2, name: 'Fuentes' })).toBeVisible();
  const beat = page.waitForResponse((r) => r.url().includes('/heartbeats'), { timeout: 40_000 });
  for (let i = 0; i < 20; i++) {
    await page.mouse.move(100 + i, 200);
    await page.waitForTimeout(1000);
  }
  const status = await (await beat).json();
  expect(status.state).toBe('active');
  expect(status.consumedSeconds).toBeGreaterThan(0);
  expect(status.remainingSeconds).toBe(600 - status.consumedSeconds);

  await page.getByRole('link', { name: 'Tu cuenta' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Lectora E2E');

  // Cookie del refresh token: HttpOnly, Secure, SameSite=Strict, limitada a /api/v1/auth
  const refresh = (await context.cookies()).find((c) => c.name === 'mb_refresh');
  expect(refresh).toMatchObject({
    httpOnly: true,
    secure: true,
    sameSite: 'Strict',
    path: '/api/v1/auth',
  });
  // Nada de la sesión en el almacenamiento del navegador
  const stored = await page.evaluate(() => JSON.stringify({ ...localStorage, ...sessionStorage }));
  expect(stored).not.toMatch(/eyJ/);

  // Al recargar, la sesión se recupera con la cookie (el access token solo vivía en memoria)
  await page.reload();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Lectora E2E');

  // Las respuestas con datos personales no se cachean
  const profileResponse = page.waitForResponse((r) => r.url().endsWith('/api/v1/me'));
  await page.reload();
  expect((await profileResponse).headers()['cache-control']).toBe('private, no-store');

  // Salida
  await page.getByRole('button', { name: 'Cerrar sesión' }).click();
  await expect(page).toHaveURL(/\/$/);
  await page.goto('/perfil');
  await expect(page).toHaveURL(/\/entrar\?volver=%2Fperfil$/);
  expect((await context.cookies()).find((c) => c.name === 'mb_refresh')).toBeUndefined();

  expect(errors).toEqual([]);
});

test('las cabeceras de seguridad llegan en páginas y API', async ({ request }) => {
  for (const path of ['/', '/entrar', '/api/v1/categories']) {
    const response = await request.get(path);
    const headers = response.headers();
    expect(headers['content-security-policy'], path).toContain("default-src 'self'");
    expect(headers['x-content-type-options'], path).toBe('nosniff');
    expect(headers['x-frame-options'], path).toBe('DENY');
    expect(headers['referrer-policy'], path).toBe('strict-origin-when-cross-origin');
    expect(headers['server'], path).toBeUndefined();
  }
  const anonymous = await request.get('/api/v1/me');
  expect(anonymous.status()).toBe(401);
});
