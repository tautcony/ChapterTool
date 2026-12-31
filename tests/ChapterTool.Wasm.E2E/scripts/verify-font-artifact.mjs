import { createHash } from 'node:crypto';
import { readFile, readdir, stat } from 'node:fs/promises';
import { dirname, extname, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../../../');
const wwwroot = resolve(repoRoot, process.env.CHAPTERTOOL_FONT_PUBLISH_ROOT ?? 'artifacts/wasm-e2e/clean-publish-runtime/wwwroot');
const origin = process.env.CHAPTERTOOL_FONT_ARTIFACT_ORIGIN ?? 'https://chaptertool.invalid';

const approvedFonts = new Map([
  ['latin-ui', { file: 'NotoSans-Regular.ttf', family: 'Noto Sans', style: 'Regular', format: 'ttf', licenseId: 'OFL-1.1', licenseFile: 'NotoSans-OFL.txt' }],
  ['monospace-ui-editor', { file: 'Iosevka-Regular.ttf', family: 'Iosevka', style: 'Regular', format: 'ttf', licenseId: 'OFL-1.1', licenseFile: 'Iosevka-OFL.txt' }],
  ['content-fallback-zh-CN', { file: 'NotoSansCJKsc-Regular.otf', family: 'Noto Sans CJK SC', style: 'Regular', format: 'otf', licenseId: 'OFL-1.1', licenseFile: 'NotoCJK-LICENSE' }],
  ['content-fallback-ja-JP', { file: 'NotoSansCJKjp-Regular.otf', family: 'Noto Sans CJK JP', style: 'Regular', format: 'otf', licenseId: 'OFL-1.1', licenseFile: 'NotoCJK-LICENSE' }],
]);

const hash = bytes => createHash('sha256').update(bytes).digest('hex');
const indexHtml = await readFile(resolve(wwwroot, 'index.html'), 'utf8');
const baseMatch = /<base\s+href="([^"]+)"/i.exec(indexHtml);
const manifestMatch = /<meta\s+name="chaptertool-font-manifest"\s+content="([^"]+)"\s*(?:\/\s*)?>/i.exec(indexHtml);
if (!baseMatch || !manifestMatch) throw new Error('The prepared index must bind a base path and font manifest.');
const baseUrl = new URL(baseMatch[1], origin);
const manifestUrl = new URL(manifestMatch[1], baseUrl);
if (manifestUrl.origin !== origin || !manifestUrl.pathname.startsWith(baseUrl.pathname)) {
  throw new Error(`The font manifest does not resolve under the configured base path: ${manifestUrl}`);
}
const manifestBytes = await readFile(resolve(wwwroot, manifestMatch[1]));
const manifestName = manifestMatch[1].split('/').at(-1);
const manifestDigest = hash(manifestBytes);
if (manifestName !== `manifest.${manifestDigest}.json`) throw new Error('The font manifest filename does not match its content digest.');
const manifest = JSON.parse(manifestBytes.toString('utf8'));
if (manifest.schemaVersion !== 1 || !Array.isArray(manifest.fonts) || manifest.fonts.length !== approvedFonts.size) {
  throw new Error('The release font manifest has an unsupported or incomplete descriptor set.');
}

const currentAssets = [];
const observedRoles = new Set();
for (const descriptor of manifest.fonts) {
  const expected = approvedFonts.get(descriptor.role);
  if (!expected || descriptor.family !== expected.family || descriptor.style !== expected.style || descriptor.format !== expected.format || descriptor.weight !== 400) {
    throw new Error(`Unexpected approved font descriptor: ${descriptor.role}`);
  }
  if (observedRoles.has(descriptor.role)) throw new Error(`The release manifest repeats a font role: ${descriptor.role}`);
  observedRoles.add(descriptor.role);
  if (!Array.isArray(descriptor.licenses) || descriptor.licenses.length === 0 || !descriptor.licenses.some(license => license.id === expected.licenseId)) {
    throw new Error(`The descriptor has no approved license notice: ${descriptor.role}`);
  }
  const bytes = await readFile(resolve(wwwroot, descriptor.url));
  if (bytes.length !== descriptor.byteLength || hash(bytes) !== descriptor.sha256) {
    throw new Error(`Font bytes do not match descriptor length/digest: ${descriptor.role}`);
  }
  currentAssets.push({ role: descriptor.role, path: descriptor.url, byteLength: bytes.length, sha256: descriptor.sha256 });
  for (const license of descriptor.licenses) {
    if (license.file !== `fonts/licenses/${expected.licenseFile}`) throw new Error(`Unexpected license path for ${descriptor.role}: ${license.file}`);
    const licensePath = resolve(wwwroot, license.file);
    const licenseInfo = await stat(licensePath).catch(() => null);
    if (!licenseInfo?.isFile()) throw new Error(`Font license asset is missing: ${license.file}`);
    const expectedLicense = await readFile(resolve(repoRoot, 'src/ChapterTool.Wasm/Assets/Fonts/Approved', expected.licenseFile));
    const actualLicense = await readFile(licensePath);
    if (!actualLicense.equals(expectedLicense)) throw new Error(`Font license bytes do not match the approved notice: ${license.file}`);
  }
}
if (observedRoles.size !== approvedFonts.size) throw new Error('The release manifest is missing an approved font role.');

const fontDir = resolve(wwwroot, 'fonts');
const fontFiles = await readdir(fontDir);
const rollbackManifestPaths = [];
for (const name of fontFiles.filter(name => /^manifest\.[a-f0-9]{64}\.json$/.test(name))) {
  const bytes = await readFile(resolve(fontDir, name));
  if (hash(bytes) !== name.slice('manifest.'.length, -'.json'.length)) throw new Error(`A retained manifest has a bad content hash: ${name}`);
  if (name !== manifestName) {
    rollbackManifestPaths.push(`fonts/${name}`);
    const previous = JSON.parse(bytes.toString('utf8'));
    if (!Array.isArray(previous.fonts)) throw new Error(`A rollback manifest has no font descriptors: ${name}`);
    for (const descriptor of previous.fonts) {
      const asset = await readFile(resolve(wwwroot, descriptor.url)).catch(() => null);
      if (!asset || asset.length !== descriptor.byteLength || hash(asset) !== descriptor.sha256) {
        throw new Error(`A rollback font does not match its manifest: ${descriptor.url}`);
      }
      for (const license of descriptor.licenses ?? []) {
        if (!(await stat(resolve(wwwroot, license.file)).catch(() => null))?.isFile()) {
          throw new Error(`A rollback license is missing: ${license.file}`);
        }
      }
    }
  }
}

async function walkFiles(directory) {
  const output = [];
  for (const entry of await readdir(directory, { withFileTypes: true })) {
    const path = resolve(directory, entry.name);
    if (entry.isDirectory()) output.push(...await walkFiles(path));
    else output.push(path);
  }
  return output;
}
const frameworkRoot = resolve(wwwroot, '_framework');
const binaries = (await walkFiles(frameworkRoot)).filter(path => ['.wasm', '.dll', '.data'].includes(extname(path).toLowerCase()));
if (binaries.length === 0) throw new Error('The prepared artifact has no .NET framework binaries.');
for (const descriptor of manifest.fonts) {
  const fontBytes = await readFile(resolve(wwwroot, descriptor.url));
  for (const binaryPath of binaries) {
    const binary = await readFile(binaryPath);
    if (binary.indexOf(fontBytes) >= 0) {
      throw new Error(`${descriptor.role} is embedded in ${relative(wwwroot, binaryPath)} as well as served as a separate asset.`);
    }
  }
}

process.stdout.write(`${JSON.stringify({
  artifact: relative(repoRoot, wwwroot).split(sep).join('/'),
  baseHref: baseMatch[1],
  resolvedManifest: manifestUrl.href,
  manifestPath: manifestMatch[1],
  manifestSha256: manifestDigest,
  fonts: currentAssets,
  rollbackManifestPaths,
  frameworkBinaryCount: binaries.length,
  embeddedFontDuplicates: 0,
}, null, 2)}\n`);
