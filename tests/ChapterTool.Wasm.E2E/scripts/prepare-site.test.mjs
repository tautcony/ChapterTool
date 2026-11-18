import assert from 'node:assert/strict';
import { mkdtemp, mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { brotliCompressSync, brotliDecompressSync, gunzipSync, gzipSync } from 'node:zlib';
import test from 'node:test';

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../../../');
const prepareScript = resolve(repoRoot, 'tests/ChapterTool.Wasm.E2E/scripts/prepare-site.mjs');

test('prepared identity, Brotli, and gzip HTML contain the same final Pages metadata', async () => {
  const artifactTempRoot = await mkdtemp(join(repoRoot, 'artifacts/wasm-e2e/.prepare-site-test-'));
  const sourceRoot = join(artifactTempRoot, 'publish', 'wwwroot');
  const docsRoot = join(artifactTempRoot, 'docs');
  const siteRoot = join(artifactTempRoot, 'site');
  try {
    await mkdir(join(sourceRoot, '_framework'), { recursive: true });
    await mkdir(join(sourceRoot, 'js'), { recursive: true });
    await mkdir(join(sourceRoot, 'css'), { recursive: true });
    await mkdir(docsRoot, { recursive: true });

    const staleHtml = [
      '<!doctype html>',
      '<html><head><base href="./" />',
      '<meta name="chaptertool-font-manifest" content="fonts/manifest.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.json" />',
      '<meta name="chaptertool-dotnet-loader" content="_framework/dotnet.abcdefghij.js" />',
      '</head><body><main id="out"></main></body></html>',
      '',
    ].join('\n');
    await writeFile(join(sourceRoot, 'index.html'), staleHtml);
    await writeFile(join(sourceRoot, 'index.html.br'), brotliCompressSync(staleHtml));
    await writeFile(join(sourceRoot, 'index.html.gz'), gzipSync(staleHtml));
    await writeFile(join(sourceRoot, '_framework', 'dotnet.abcdefghij.js'), 'export {};');
    await writeFile(join(sourceRoot, 'js', 'browser-startup.mjs'), 'export {};');
    await writeFile(join(sourceRoot, 'css', 'browser-host.css'), '');
    await writeFile(join(docsRoot, 'index.html'), '<!doctype html><html></html>');

    const result = spawnSync(process.execPath, [
      prepareScript,
      '--publish', sourceRoot,
      '--api-docs', docsRoot,
      '--site', siteRoot,
      '--base-href', '/ChapterTool/',
    ], { cwd: repoRoot, encoding: 'utf8' });
    assert.equal(result.status, 0, `${result.stdout}\n${result.stderr}`);

    const appRoot = join(siteRoot, 'ChapterTool');
    const identity = await readFile(join(appRoot, 'index.html'));
    const brotli = brotliDecompressSync(await readFile(join(appRoot, 'index.html.br')));
    const gzip = gunzipSync(await readFile(join(appRoot, 'index.html.gz')));
    assert.deepEqual(brotli, identity);
    assert.deepEqual(gzip, identity);

    const html = identity.toString('utf8');
    assert.match(html, /<base href="\/ChapterTool\/"/);
    assert.match(html, /<meta name="chaptertool-font-manifest" content="fonts\/manifest\.[a-f0-9]{64}\.json"/);
    assert.match(html, /<meta name="chaptertool-dotnet-loader" content="_framework\/dotnet\.abcdefghij\.js"/);
    assert.doesNotMatch(html, /content="_framework\/dotnet\.js"/);
  } finally {
    await rm(artifactTempRoot, { recursive: true, force: true });
  }
});
