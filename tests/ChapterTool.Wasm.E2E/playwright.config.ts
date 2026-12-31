import { defineConfig } from '@playwright/test';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const suiteDir = dirname(fileURLToPath(import.meta.url));
const baseURL = process.env.CHAPTERTOOL_E2E_BASE_URL ?? 'http://127.0.0.1:5261/ChapterTool/';
process.env.CHAPTERTOOL_E2E_BASE_URL = baseURL;
process.env.CHAPTERTOOL_E2E_PAGES_ARTIFACT = 'true';
const runSuffix = process.env.E2E_RUN_NAME ? `-${process.env.E2E_RUN_NAME}` : '';

export default defineConfig({
  testDir: './specs',
  outputDir: `../../artifacts/wasm-e2e/results${runSuffix}`,
  fullyParallel: Boolean(process.env.E2E_SHARD),
  workers: 1,
  forbidOnly: Boolean(process.env.CI),
  retries: 0,
  failOnFlakyTests: Boolean(process.env.CI),
  timeout: 90_000,
  globalTimeout: process.env.CI ? 10 * 60_000 : undefined,
  maxFailures: process.env.CI ? 3 : 0,
  expect: { timeout: 15_000 },
  reporter: [
    ['list'],
    ['html', { outputFolder: `../../artifacts/wasm-e2e/report${runSuffix}`, open: 'never' }],
    ['junit', { outputFile: `../../artifacts/wasm-e2e/junit${runSuffix}.xml` }],
  ],
  use: {
    baseURL,
    locale: 'en-US',
    viewport: { width: 1280, height: 800 },
    acceptDownloads: true,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    video: 'retain-on-failure',
  },
  webServer: {
    command: 'npm run serve:published -- --root ../../artifacts/wasm-e2e/site --port 5261',
    cwd: suiteDir,
    url: baseURL,
    reuseExistingServer: false,
    timeout: 30_000,
    stdout: 'pipe',
    stderr: 'pipe',
  },
  projects: [
    { name: 'chromium', use: { browserName: 'chromium' } },
    { name: 'firefox', use: { browserName: 'firefox' } },
    { name: 'webkit', use: { browserName: 'webkit' } },
  ],
});
