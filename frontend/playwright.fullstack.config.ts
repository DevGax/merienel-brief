import { defineConfig, devices } from '@playwright/test';

/**
 * E2E de extremo a extremo contra el stack real de Docker (Caddy + API + PostgreSQL + Mailpit).
 * Requiere el stack levantado con deploy/docker-compose.mailpit.yml (ver docs/TESTING.md).
 */
export default defineConfig({
  testDir: './e2e-fullstack',
  fullyParallel: false,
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
