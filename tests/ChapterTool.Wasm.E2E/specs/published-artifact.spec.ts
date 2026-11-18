import { createHash } from 'node:crypto';
import { expect, test } from '../support/fixtures';

test('Pages-shaped Release artifact serves its entry point, hashed runtime, font manifest, docs, and real 404s', async ({ page }) => {
  test.skip(process.env.CHAPTERTOOL_E2E_PAGES_ARTIFACT !== 'true', 'This check requires the prepared Pages artifact.');

  const requestedPaths: string[] = [];
  const artifactOrigin = new URL(process.env.CHAPTERTOOL_E2E_BASE_URL ?? 'http://127.0.0.1/').origin;
  page.on('request', request => {
    const url = new URL(request.url());
    if (url.origin === artifactOrigin) requestedPaths.push(url.pathname);
  });
  const entry = await page.goto('./');
  expect(entry?.status()).toBe(200);
  await expect(page.locator('#out')).toHaveAttribute('data-app-ready', 'true');
  const htmlResponse = await page.request.get(page.url());
  const html = await htmlResponse.text();
  const basePath = /<base\s+href="([^"]+)"/i.exec(html)?.[1];
  const loaderPath = /<meta\s+name="chaptertool-dotnet-loader"\s+content="([^"]+)"/i.exec(html)?.[1];
  const manifestPath = /<meta\s+name="chaptertool-font-manifest"\s+content="([^"]+)"/i.exec(html)?.[1];
  expect(basePath).toBe('/ChapterTool/');
  expect(loaderPath).toBeTruthy();
  expect(manifestPath).toMatch(/^fonts\/manifest\.[a-f0-9]{64}\.json$/);

  const baseUrl = new URL(basePath!, page.url());
  const hashedLoaderPath = new URL(loaderPath!, baseUrl).pathname;
  expect(requestedPaths).toContain(hashedLoaderPath);
  expect(requestedPaths).not.toContain(`${basePath}_framework/dotnet.js`);
  const root = await page.request.get(new URL('/', baseUrl).href, { maxRedirects: 0 });
  expect(root.status()).toBe(302);
  expect(root.headers().location).toBe('/ChapterTool/');
  const loader = await page.request.get(new URL(loaderPath!, baseUrl).href);
  expect(loader.status()).toBe(200);
  const manifestResponse = await page.request.get(new URL(manifestPath!, baseUrl).href);
  expect(manifestResponse.status()).toBe(200);
  const manifest = await manifestResponse.json() as { fonts: Array<{ url: string; byteLength: number; sha256: string }> };
  expect(manifest.fonts).toHaveLength(4);
  for (const font of manifest.fonts) {
    const response = await page.request.get(new URL(font.url, baseUrl).href);
    expect(response.status()).toBe(200);
    const bytes = await response.body();
    expect(bytes.length).toBe(font.byteLength);
    expect(createHash('sha256').update(bytes).digest('hex')).toBe(font.sha256);
  }

  const docs = await page.request.get(new URL('docs/', baseUrl).href);
  expect(docs.status()).toBe(200);
  expect((await docs.text()).toLowerCase()).toContain('<html');

  const missing = await page.request.get(new URL('__e2e_missing__/missing-asset.js', baseUrl).href);
  expect(missing.status()).toBe(404);
});
