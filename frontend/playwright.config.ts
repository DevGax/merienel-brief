import { defineConfig, devices } from '@playwright/test';

/**
 * Pruebas E2E sobre el build de producción (prerender incluido), servido como lo sirve Caddy.
 * La API se simula por ruta en cada prueba: aquí se verifica la interfaz, no el backend.
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: !!process.env['CI'],
  retries: process.env['CI'] ? 1 : 0,
  reporter: process.env['CI'] ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: 'http://localhost:4300',
    locale: 'es-ES',
    timezoneId: 'Europe/Madrid',
    trace: 'retain-on-failure',
  },
  projects: [
    {
      name: 'chromium',
      testIgnore: /performance\.spec\.ts$/,
      use: { ...devices['Desktop Chrome'] },
    },
    // El presupuesto de rendimiento se mide solo, al final, sin otras pruebas compitiendo por la CPU.
    {
      name: 'rendimiento',
      testMatch: /performance\.spec\.ts$/,
      dependencies: ['chromium'],
      use: { ...devices['Desktop Chrome'] },
    },
  ],
  webServer: {
    command: 'node e2e/static-server.mjs',
    url: 'http://localhost:4300',
    reuseExistingServer: !process.env['CI'],
  },
});
