import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtemp, mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { spawnSync } from 'node:child_process';
import test from 'node:test';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('../..', import.meta.url)));
const script = resolve(repoRoot, 'scripts/ci/prepare-font-cache-update-artifact.mjs');

function sha256(bytes) {
  return createHash('sha256').update(bytes).digest('hex');
}

test('prepares an app-update artifact with the same font identity and a changed app assembly', async () => {
  const workspace = await mkdtemp(resolve(repoRoot, 'artifacts/wasm-e2e/font-update-fixture-'));
  try {
    const primary = join(workspace, 'primary');
    const updated = join(workspace, 'updated');
    const fontFiles = [
      ['latin-ui', 'Noto Sans', 'ttf'],
      ['monospace-ui-editor', 'Iosevka', 'ttf'],
      ['content-fallback-zh-CN', 'Noto Sans CJK SC', 'otf'],
      ['content-fallback-ja-JP', 'Noto Sans CJK JP', 'otf'],
    ];
    const fonts = [];
    await mkdir(join(primary, 'fonts'), { recursive: true });
    await mkdir(join(updated, '_framework'), { recursive: true });
    await mkdir(join(primary, '_framework'), { recursive: true });
    for (const [index, [role, family, format]] of fontFiles.entries()) {
      const bytes = Buffer.from(`font bytes ${index}`);
      const digest = sha256(bytes);
      const url = `fonts/${family.replaceAll(' ', '')}.${digest}.${format}`;
      await writeFile(join(primary, url), bytes);
      fonts.push({ role, family, style: 'Regular', weight: 400, format, url, byteLength: bytes.length, sha256: digest });
    }
    const manifest = Buffer.from(JSON.stringify({ schemaVersion: 1, fonts }));
    const manifestPath = `fonts/manifest.${sha256(manifest)}.json`;
    await writeFile(join(primary, manifestPath), manifest);
    await writeFile(join(primary, 'index.html'), `<base href="/ChapterTool/" /><meta name="chaptertool-font-manifest" content="${manifestPath}" />`);
    await writeFile(join(updated, 'index.html'), '<base href="/" /><meta name="chaptertool-font-manifest" content="" />');
    await writeFile(join(primary, '_framework', 'ChapterTool.Wasm.primary.wasm'), Buffer.from('primary application module'));
    await writeFile(join(updated, '_framework', 'ChapterTool.Wasm.updated.wasm'), Buffer.from('updated application module'));

    const result = spawnSync(process.execPath, [script], {
      cwd: repoRoot,
      encoding: 'utf8',
      env: {
        ...process.env,
        CHAPTERTOOL_FONT_PUBLISH_ROOT: relativeArtifactPath(primary),
        CHAPTERTOOL_E2E_UPDATED_PUBLISH_ROOT: relativeArtifactPath(updated),
      },
    });
    assert.equal(result.status, 0, result.stderr || result.stdout);
    assert.match(result.stdout, /"sameFontManifestBytes": true/);
    assert.match(result.stdout, /"applicationAssemblyChanged": true/);
    assert.deepEqual(await readFile(join(updated, manifestPath)), manifest);
    const updatedHtml = await readFile(join(updated, 'index.html'), 'utf8');
    assert.equal(updatedHtml.includes('<base href="/ChapterTool/"'), true);
    assert.equal(updatedHtml.includes(`content="${manifestPath}"`), true);
  } finally {
    await rm(workspace, { recursive: true, force: true });
  }
});

function relativeArtifactPath(path) {
  return path.slice(repoRoot.length + 1).replaceAll('\\', '/');
}
