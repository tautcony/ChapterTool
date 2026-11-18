import { defineConfig } from '@playwright/test';

const baseURL = 'http://127.0.0.1:5375/ChapterTool/';
process.env.CHAPTERTOOL_E2E_BASE_URL = baseURL;
process.env.CHAPTERTOOL_E2E_PAGES_ARTIFACT = 'true';

export default defineConfig({
  testDir: './specs',
  outputDir: '../../artifacts/wasm-e2e/results-p02-logdiag',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 90_000,
  expect: { timeout: 15_000 },
  reporter: [
    ['list'],
    ['junit', { outputFile: '../../artifacts/wasm-e2e/junit-p02-logdiag.xml' }],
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
  projects: [
    { name: 'chromium', use: { browserName: 'chromium' } },
  ],
});
