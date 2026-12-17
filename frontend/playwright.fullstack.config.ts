import { defineConfig, devices } from '@playwright/test';

/**
 * E2E de extremo a extremo contra el stack real de Docker (Caddy + API + PostgreSQL + Mailpit).
 * Requiere el stack recién levantado con deploy/docker-compose.mailpit.yml y docker-compose.e2e.yml
 * (ver docs/TESTING.md).
 */
export default defineConfig({
  testDir: './e2e-fullstack',
  fullyParallel: false,
  // Un solo worker y en orden: el flujo del pipeline publica la edición de hoy y archiva la sembrada.
  workers: 1,
  forbidOnly: !!process.env['CI'],
  retries: 0,
  reporter: process.env['CI']
    ? [['list'], ['html', { open: 'never', outputFolder: 'playwright-report-fullstack' }]]
    : 'list',
  use: {
    baseURL: process.env['FULLSTACK_URL'] ?? 'http://localhost:8080',
    locale: 'es-ES',
    timezoneId: 'Europe/Madrid',
    trace: 'retain-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
