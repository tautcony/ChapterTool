import assert from 'node:assert/strict';
import test from 'node:test';
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, resolve } from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../..');

test('stage-browser-publish rewrites dotnet loader and removes stale compressed index files', async () => {
  const temporaryRoot = await mkdtemp(resolve(tmpdir(), 'chaptertool-stage-browser-'));
  try {
    const stagedScript = resolve(temporaryRoot, 'scripts/ci/stage-browser-publish.mjs');
    const sourceRoot = resolve(temporaryRoot, 'artifacts/wasm-e2e/publish/wwwroot');
    const publishRoot = resolve(sourceRoot, '..');
    await mkdir(dirname(stagedScript), { recursive: true });
    await cp(resolve(repoRoot, 'scripts/ci/stage-browser-publish.mjs'), stagedScript);
    await mkdir(resolve(sourceRoot, '_framework'), { recursive: true });
    await writeFile(resolve(sourceRoot, 'index.html'), '<meta name="chaptertool-dotnet-loader" content="" />');
    for (const suffix of ['.br', '.gz']) {
      await writeFile(resolve(sourceRoot, 'index.html' + suffix), 'stale');
    }
    await writeFile(resolve(sourceRoot, '_framework/dotnet.hash.js'), 'export {};');
    await writeFile(resolve(publishRoot, 'ChapterTool.Wasm.staticwebassets.endpoints.json'), JSON.stringify({
      Endpoints: [{ Route: '_framework/dotnet.js', Selectors: [], AssetFile: '_framework/dotnet.hash.js' }],
    }));

    const environment = { ...process.env };
    delete environment.CHAPTERTOOL_WASM_STAGE_WWWROOT;
    delete environment.CHAPTERTOOL_WASM_PUBLISH_WWWROOT;
    const result = spawnSync(process.execPath, [stagedScript], {
      cwd: temporaryRoot,
      encoding: 'utf8',
      env: environment,
    });
    assert.equal(result.status, 0, `${result.stdout}\n${result.stderr}`);
    const stagedHtml = await readFile(resolve(sourceRoot, 'index.html'), 'utf8');
    for (const suffix of ['.br', '.gz']) {
      await assert.rejects(readFile(resolve(sourceRoot, 'index.html' + suffix)), { code: 'ENOENT' });
    }
    assert.match(stagedHtml, /content="_framework\/dotnet\.hash\.js"/);
    assert.doesNotMatch(stagedHtml, /content="_framework\/dotnet\.js"/);
  } finally {
    await rm(temporaryRoot, { recursive: true, force: true });
  }
});
