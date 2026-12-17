import { Page } from '@playwright/test';

import {
  CATEGORIES,
  allowFailedRequests,
  expect,
  expectNoHorizontalScroll,
  expectNoSeriousViolations,
  mockApi,
  test,
} from './support';

const USER = {
  id: 'u-1',
  email: 'lectora@example.com',
  displayName: 'Lectora',
  roles: ['Reader'],
  mfaEnabled: false,
};
const MFA_OFF = { enabled: false, required: false, recoveryCodesLeft: 0 };
const PROFILE = {
  ...USER,
  timeZone: 'Europe/Madrid',
  pendingTimeZone: null,
  pendingTimeZoneEffectiveAt: null,
  timeZoneChangeAvailableAt: null,
  createdAt: '2026-12-01T10:00:00Z',
};
const PREFERENCES = {
  theme: 'system',
  fontScalePercent: 100,
  reducedMotion: false,
  preferredCategoryIds: [],
};

const ACCOUNT_PAGES = [
  { path: '/registro', h1: 'Crea tu cuenta' },
  { path: '/entrar', h1: 'Entra en tu cuenta' },
  { path: '/recuperar-contrasena', h1: 'Recupera tu contraseña' },
  { path: '/restablecer-contrasena?u=x&t=y', h1: 'Elige una contraseña nueva' },
] as const;

for (const width of [360, 1280] as const) {
  test.describe(`${width}px`, () => {
    test.use({ viewport: { width, height: 900 } });

    for (const { path, h1 } of ACCOUNT_PAGES) {
      for (const theme of ['light', 'dark'] as const) {
        test(`${path} (${theme}) es accesible, no desborda y no se indexa`, async ({ page }) => {
          await mockApi(page);
          await page.emulateMedia({ colorScheme: theme });
          await page.goto(path);
          await expect(page.getByRole('heading', { level: 1 })).toHaveText(h1);
          await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', 'noindex');
          await expectNoHorizontalScroll(page);
          await expectNoSeriousViolations(page);
        });
      }
    }
  });
}

test('el perfil sin sesión lleva a /entrar con la ruta de vuelta', async ({ page }) => {
  await mockApi(page);
  await page.goto('/perfil');
  await expect(page).toHaveURL(/\/entrar\?volver=%2Fperfil$/);
});

test('el registro muestra los errores por campo y la confirmación de envío', async ({ page }) => {
  await mockApi(page);
  let body: unknown;
  await page.route('**/api/v1/auth/register', async (route) => {
    body = route.request().postDataJSON();
    await route.fulfill({ status: 202, json: { message: 'ok' } });
  });
  await page.goto('/registro');

  await page.getByRole('button', { name: 'Crear cuenta' }).click();
  await expect(page.getByLabel('Correo electrónico')).toHaveAttribute('aria-invalid', 'true');
  await expect(page.getByText('Este campo es obligatorio.').first()).toBeVisible();

  await page.getByLabel('Correo electrónico').fill('lectora@example.com');
  await page.getByLabel('Contraseña', { exact: true }).fill('una frase larga y propia');
  await page.getByRole('button', { name: 'Crear cuenta' }).click();

  await expect(page.getByRole('status')).toContainText('lectora@example.com');
  expect(body).toMatchObject({ email: 'lectora@example.com', timeZone: 'Europe/Madrid' });
});

test('los errores de la política de contraseñas del servidor se muestran en su campo', async ({
  page,
  consoleErrors,
}) => {
  allowFailedRequests(consoleErrors, 400);
  await mockApi(page);
  await page.route('**/api/v1/auth/register', (route) =>
    route.fulfill({
      status: 400,
      contentType: 'application/problem+json',
      body: JSON.stringify({
        type: 'https://merienel-brief/problems/validation',
        title: 'Hay datos que corregir',
        status: 400,
        errors: { password: ['Esa contraseña es demasiado común. Elige otra.'] },
      }),
    }),
  );
  await page.goto('/registro');
  await page.getByLabel('Correo electrónico').fill('lectora@example.com');
  await page.getByLabel('Contraseña', { exact: true }).fill('password1234');
  await page.getByRole('button', { name: 'Crear cuenta' }).click();

  await expect(page.getByText('Esa contraseña es demasiado común. Elige otra.')).toBeVisible();
  await expect(page.getByLabel('Contraseña', { exact: true })).toHaveAttribute(
    'aria-invalid',
    'true',
  );
});

test('acceso sin verificar ofrece reenviar la confirmación', async ({ page, consoleErrors }) => {
  allowFailedRequests(consoleErrors, 403);
  await mockApi(page);
  await page.route('**/api/v1/auth/login', (route) =>
    route.fulfill({
      status: 403,
      contentType: 'application/problem+json',
      body: JSON.stringify({
        type: 'https://merienel-brief/problems/email-not-verified',
        title: 'Confirma tu correo',
        detail: 'Antes de entrar, confirma tu correo con el enlace que te enviamos.',
        status: 403,
      }),
    }),
  );
  await page.route('**/api/v1/auth/resend-verification', (route) =>
    route.fulfill({ status: 202, json: {} }),
  );
  await page.goto('/entrar');
  await page.getByLabel('Correo electrónico').fill('lectora@example.com');
  await page.getByLabel('Contraseña', { exact: true }).fill('una frase larga y propia');
  await page.getByRole('button', { name: 'Entrar' }).click();

  await expect(page.getByRole('alert')).toContainText('confirma tu correo');
  await page.getByRole('button', { name: 'Reenviar el correo de confirmación' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'nuevo enlace' })).toBeVisible();
});

async function mockSignedInApi(page: Page) {
  await mockApi(page);
  await page.route('**/api/v1/auth/login', (route) =>
    route.fulfill({
      json: {
        accessToken: 'token-de-prueba',
        accessTokenExpiresAt: new Date(Date.now() + 600_000).toISOString(),
        user: USER,
        mfa: false,
      },
    }),
  );
  await page.route('**/api/v1/auth/mfa', (route) => route.fulfill({ json: MFA_OFF }));
  await page.route('**/api/v1/me', (route) => {
    expect(route.request().headers()['authorization']).toBe('Bearer token-de-prueba');
    return route.fulfill({ json: PROFILE });
  });
  await page.route('**/api/v1/me/preferences', (route) =>
    route.request().method() === 'PUT'
      ? route.fulfill({ json: route.request().postDataJSON() })
      : route.fulfill({ json: PREFERENCES }),
  );
  await page.route('**/api/v1/auth/logout', (route) => route.fulfill({ status: 204 }));
  await page.route('**/api/v1/reading/status', (route) =>
    route.fulfill({
      json: {
        remainingSeconds: 600,
        consumedSeconds: 0,
        state: 'available',
        usageDate: '2026-12-15',
        resetsAt: '2026-12-15T23:00:00Z',
        serverTime: '2026-12-15T10:00:00Z',
      },
    }),
  );
}

test('entrar, ver el perfil, aplicar preferencias y salir', async ({ page }) => {
  await mockSignedInApi(page);
  await page.goto('/entrar?volver=%2Fperfil');
  await page.getByLabel('Correo electrónico').fill('lectora@example.com');
  await page.getByLabel('Contraseña', { exact: true }).fill('una frase larga y propia');
  await page.getByRole('button', { name: 'Entrar' }).click();

  await expect(page).toHaveURL(/\/perfil$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Lectora');
  await expect(page.getByRole('link', { name: 'Tu cuenta' })).toBeVisible();
  await expect(page.getByLabel(CATEGORIES[0].name)).toBeVisible();
  await expectNoSeriousViolations(page);

  // El token nunca se guarda en el almacenamiento del navegador.
  const stored = await page.evaluate(() => JSON.stringify({ ...localStorage, ...sessionStorage }));
  expect(stored).not.toContain('token-de-prueba');

  await page.getByLabel('Oscuro').check();
  await page.getByLabel('Reducir animaciones').check();
  await page.getByRole('button', { name: 'Guardar preferencias' }).click();
  await expect(page.getByText('Preferencias guardadas.')).toBeVisible();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  await expect(page.locator('html')).toHaveAttribute('data-reduced-motion', '');

  await page.getByRole('button', { name: 'Cerrar sesión' }).click();
  await expect(page).toHaveURL(/\/$/);
  await expect(page.getByRole('link', { name: 'Entrar' })).toBeVisible();
  await expect(page.locator('html')).not.toHaveAttribute('data-reduced-motion');
});

test('con verificación en dos pasos, la contraseña lleva a pedir el código', async ({
  page,
  consoleErrors,
}) => {
  allowFailedRequests(consoleErrors, 401);
  await mockSignedInApi(page);
  await page.route('**/api/v1/auth/login', (route) =>
    route.fulfill({
      json: { mfaRequired: true, challenge: 'reto-firmado', expiresAt: '2099-01-01T00:00:00Z' },
    }),
  );
  let attempts = 0;
  await page.route('**/api/v1/auth/login/mfa', (route) => {
    expect(route.request().postDataJSON().challenge).toBe('reto-firmado');
    attempts += 1;
    return attempts === 1
      ? route.fulfill({
          status: 401,
          contentType: 'application/problem+json',
          body: JSON.stringify({
            type: 'https://merienel-brief/problems/invalid-mfa-code',
            title: 'El código no es válido',
            detail: 'Revisa el código de tu app (cambia cada 30 segundos).',
            status: 401,
          }),
        })
      : route.fulfill({
          json: {
            accessToken: 'token-de-prueba',
            accessTokenExpiresAt: new Date(Date.now() + 600_000).toISOString(),
            user: { ...USER, mfaEnabled: true },
            mfa: true,
          },
        });
  });

  await page.goto('/entrar?volver=%2Fperfil');
  await page.getByLabel('Correo electrónico').fill('lectora@example.com');
  await page.getByLabel('Contraseña', { exact: true }).fill('una frase larga y propia');
  await page.getByRole('button', { name: 'Entrar' }).click();

  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Verificación en dos pasos');
  const code = page.getByLabel('Código');
  await expect(code).toHaveAttribute('autocomplete', 'one-time-code');
  await expectNoSeriousViolations(page);
  await code.fill('000000');
  await page.getByRole('button', { name: 'Verificar' }).click();
  await expect(page.getByRole('alert')).toContainText('cambia cada 30 segundos');

  await code.fill('123456');
  await page.getByRole('button', { name: 'Verificar' }).click();
  await expect(page).toHaveURL(/\/perfil$/);
});

test('activar la verificación en dos pasos muestra la clave y los códigos de recuperación', async ({
  page,
}) => {
  await mockSignedInApi(page);
  let enabled = false;
  await page.route('**/api/v1/auth/mfa', (route) =>
    route.fulfill({
      json: enabled ? { enabled: true, required: false, recoveryCodesLeft: 10 } : MFA_OFF,
    }),
  );
  await page.route('**/api/v1/auth/mfa/setup', (route) => {
    expect(route.request().headers()['x-csrf']).toBe('1');
    return route.fulfill({
      json: {
        sharedKey: 'abcd efgh ijkl mnop',
        authenticatorUri: 'otpauth://totp/MERIENEL%20BRIEF:lectora%40example.com?secret=ABCD',
      },
    });
  });
  await page.route('**/api/v1/auth/mfa/enable', (route) => {
    expect(route.request().postDataJSON()).toEqual({ code: '123456' });
    enabled = true;
    return route.fulfill({ json: { recoveryCodes: ['AAAAA-11111', 'BBBBB-22222'] } });
  });
  await page.route('**/api/v1/auth/refresh', (route) =>
    route.fulfill({
      json: {
        accessToken: 'token-de-prueba',
        accessTokenExpiresAt: new Date(Date.now() + 600_000).toISOString(),
        user: { ...USER, mfaEnabled: enabled },
        mfa: enabled,
      },
    }),
  );

  await page.goto('/perfil');
  await page.getByRole('button', { name: 'Configurar la verificación en dos pasos' }).click();
  await expect(page.getByText('abcd efgh ijkl mnop')).toBeVisible();
  await expect(page.getByRole('link', { name: 'abrirla directamente en la app' })).toHaveAttribute(
    'href',
    /^otpauth:\/\/totp\//,
  );
  await page.getByLabel('Escribe el código de 6 dígitos que muestra la app').fill('123456');
  await page.getByRole('button', { name: 'Activar' }).click();

  const codes = page.getByRole('list', { name: 'Códigos de recuperación' });
  await expect(codes.getByRole('listitem')).toHaveCount(2);
  await expect(codes).toContainText('AAAAA-11111');
  await expectNoSeriousViolations(page);
  await page.getByRole('button', { name: 'Ya los he guardado' }).click();
  await expect(page.getByText('Te quedan 10 códigos de recuperación.')).toBeVisible();
});
