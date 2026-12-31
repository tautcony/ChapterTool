import { createHash } from 'node:crypto';
import { cp, mkdir, readFile, readdir, rm, stat, writeFile } from 'node:fs/promises';
import { dirname, isAbsolute, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const artifactRoot = resolve(repoRoot, 'artifacts/wasm-e2e');
const primaryRoot = resolve(repoRoot, process.env.CHAPTERTOOL_FONT_PUBLISH_ROOT ?? 'artifacts/wasm-e2e/publish/wwwroot');
const updatedRoot = resolve(repoRoot, process.env.CHAPTERTOOL_E2E_UPDATED_PUBLISH_ROOT ?? 'artifacts/wasm-e2e/publish-update-stage/wwwroot');

function assertArtifactPath(path, label) {
  const rel = relative(artifactRoot, path);
  if (rel === '' || rel === '..' || rel.startsWith(`..${sep}`) || isAbsolute(rel)) {
    throw new Error(`${label} must be a child of artifacts/wasm-e2e: ${path}`);
  }
}

function digest(bytes) {
  return createHash('sha256').update(bytes).digest('hex');
}

async function readManifest(root) {
  const html = await readFile(resolve(root, 'index.html'), 'utf8');
  const path = /<meta\s+name="chaptertool-font-manifest"\s+content="(fonts\/manifest\.[a-f0-9]{64}\.json)"/i.exec(html)?.[1];
  if (!path) throw new Error(`The published app has no content-hashed font manifest: ${root}`);
  const bytes = await readFile(resolve(root, path));
  const expectedHash = path.slice('fonts/manifest.'.length, -'.json'.length);
  if (digest(bytes) !== expectedHash) throw new Error(`The font manifest digest is invalid: ${root}/${path}`);
  return { path, bytes, value: JSON.parse(bytes.toString('utf8')) };
}

async function collectAppAssemblies(root) {
  const framework = resolve(root, '_framework');
  const files = [];
  async function visit(directory) {
    for (const entry of await readdir(directory, { withFileTypes: true })) {
      const path = resolve(directory, entry.name);
      if (entry.isDirectory()) await visit(path);
      else if (/^ChapterTool\.Wasm.*\.wasm$/i.test(entry.name)) files.push(path);
    }
  }
  await visit(framework);
  if (files.length !== 1) throw new Error(`Expected one ChapterTool.Wasm assembly in ${framework}; found ${files.length}.`);
  const bytes = await readFile(files[0]);
  return { path: relative(root, files[0]).split(sep).join('/'), digest: digest(bytes), byteLength: bytes.length };
}

assertArtifactPath(primaryRoot, 'Primary publish root');
assertArtifactPath(updatedRoot, 'Updated publish root');
if (!(await stat(resolve(primaryRoot, 'index.html')).catch(() => null))) throw new Error(`Primary browser artifact is missing: ${primaryRoot}`);
if (!(await stat(resolve(updatedRoot, 'index.html')).catch(() => null))) throw new Error(`Updated browser artifact is missing: ${updatedRoot}`);

const primaryManifest = await readManifest(primaryRoot);
const primaryFonts = primaryManifest.value.fonts;
if (!Array.isArray(primaryFonts) || primaryFonts.length !== 4) throw new Error('The primary artifact does not contain the four approved font descriptors.');

const updatedHtmlPath = resolve(updatedRoot, 'index.html');
let updatedHtml = await readFile(updatedHtmlPath, 'utf8');
const primaryHtml = await readFile(resolve(primaryRoot, 'index.html'), 'utf8');
const baseHref = /<base\s+href="([^"]+)"/i.exec(primaryHtml)?.[1];
if (!baseHref) throw new Error('The primary app entry point has no base href.');
updatedHtml = updatedHtml.replace(/(<base\s+href=")[^"]+("\s*(?:\/\s*)?>)/i, `$1${baseHref}$2`);
const fontManifestTag = /<meta\s+name="chaptertool-font-manifest"\s+content="[^"]*"\s*(?:\/\s*)?>/i.exec(primaryHtml)?.[0];
if (!fontManifestTag) throw new Error('The primary app entry point has no browser font manifest slot.');
const updatedFontManifestTag = /<meta\s+name="chaptertool-font-manifest"\s+content="[^"]*"\s*(?:\/\s*)?>/i;
if (!updatedFontManifestTag.test(updatedHtml)) throw new Error('The updated app entry point has no browser font manifest slot.');
updatedHtml = updatedHtml.replace(updatedFontManifestTag, fontManifestTag);
await writeFile(updatedHtmlPath, updatedHtml, 'utf8');

await rm(resolve(updatedRoot, 'fonts'), { recursive: true, force: true });
await mkdir(updatedRoot, { recursive: true });
await cp(resolve(primaryRoot, 'fonts'), resolve(updatedRoot, 'fonts'), { recursive: true });

const updatedManifest = await readManifest(updatedRoot);
if (updatedManifest.path !== primaryManifest.path || !updatedManifest.bytes.equals(primaryManifest.bytes)) {
  throw new Error('The application-update artifact does not retain the exact primary font manifest.');
}
for (const descriptor of primaryFonts) {
  const bytes = await readFile(resolve(updatedRoot, descriptor.url));
  if (bytes.length !== descriptor.byteLength || digest(bytes) !== descriptor.sha256) {
    throw new Error(`The application-update font bytes changed: ${descriptor.url}`);
  }
}

const primaryAssembly = await collectAppAssemblies(primaryRoot);
const updatedAssembly = await collectAppAssemblies(updatedRoot);
if (primaryAssembly.path === updatedAssembly.path && primaryAssembly.digest === updatedAssembly.digest) {
  throw new Error('The application-update artifact has the same ChapterTool.Wasm assembly identity and bytes.');
}

process.stdout.write(`${JSON.stringify({
  primaryManifest: primaryManifest.path,
  updatedManifest: updatedManifest.path,
  sameFontManifestBytes: true,
  sameFontUrlsAndDigests: true,
  primaryAssembly,
  updatedAssembly,
  applicationAssemblyChanged: true,
}, null, 2)}\n`);
