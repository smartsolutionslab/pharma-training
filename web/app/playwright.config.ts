import { defineConfig, devices } from '@playwright/test';

/** End-to-end tests against the running application: start the AppHost, then pnpm e2e. */
export default defineConfig({
  testDir: './e2e',
  // For #786's measurement only; the next commit sets the count it chose.
  workers: process.env.E2E_WORKERS ? Number(process.env.E2E_WORKERS) : undefined,
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5173',
    trace: 'retain-on-failure',
    // The app starts in German, the fallback language; e2e/language.spec.ts switches to English.
    locale: 'de-DE',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
