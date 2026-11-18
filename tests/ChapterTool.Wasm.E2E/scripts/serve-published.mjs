import { createReadStream } from 'node:fs';
import { realpath, stat } from 'node:fs/promises';
import { createServer } from 'node:http';
import { extname, isAbsolute, relative, resolve, sep } from 'node:path';

function option(name, fallback) {
  const index = process.argv.indexOf(name);
  return index < 0 ? fallback : process.argv[index + 1];
}

const siteRootArgument = option('--root', '../../artifacts/wasm-e2e/site');
const appRootArgument = option('--app-root', null);
const basePath = option('--base-path', '/ChapterTool/');
if (!basePath.startsWith('/') || !basePath.endsWith('/') || basePath.includes('..')) {
  throw new Error(`Invalid base path: ${basePath}`);
}
const root = appRootArgument ? null : await realpath(resolve(process.cwd(), siteRootArgument));
const port = Number(option('--port', '5261'));
if (!Number.isInteger(port) || port < 1 || port > 65535) throw new Error('Invalid port');

const mimeTypes = new Map([
  ['.css', 'text/css; charset=utf-8'], ['.html', 'text/html; charset=utf-8'],
  ['.ico', 'image/x-icon'], ['.js', 'text/javascript; charset=utf-8'],
  ['.mjs', 'text/javascript; charset=utf-8'],
  ['.json', 'application/json; charset=utf-8'], ['.map', 'application/json; charset=utf-8'],
  ['.png', 'image/png'], ['.svg', 'image/svg+xml'], ['.txt', 'text/plain; charset=utf-8'],
  ['.otf', 'font/otf'], ['.ttf', 'font/ttf'],
  ['.wasm', 'application/wasm'], ['.webmanifest', 'application/manifest+json'],
  ['.woff', 'font/woff'], ['.woff2', 'font/woff2'], ['.xml', 'application/xml; charset=utf-8'],
]);
const fingerprintedAsset = /\.[a-z0-9_-]{10,64}\.[^.]+$/i;
const primaryAppRoot = await realpath(resolve(process.cwd(), appRootArgument ?? resolve(root, 'ChapterTool')));
const updateRootArgument = process.env.CHAPTERTOOL_E2E_UPDATED_ARTIFACT_ROOT;
const updatedAppRoot = updateRootArgument ? await realpath(resolve(process.cwd(), updateRootArgument)) : null;
let appRoot = primaryAppRoot;
if (updatedAppRoot) {
  const allowedUpdateRoot = resolve(process.cwd(), '../../artifacts/wasm-e2e');
  if (!withinDirectory(allowedUpdateRoot, updatedAppRoot)) {
    throw new Error(`Updated app root must stay under artifacts/wasm-e2e: ${updatedAppRoot}`);
  }
}
const appStat = await stat(primaryAppRoot).catch(() => null);
if (!appStat?.isDirectory() || !(await stat(resolve(appRoot, 'index.html')).catch(() => null))) {
  throw new Error(`Browser app wwwroot with index.html not found: ${primaryAppRoot}`);
}
if (updatedAppRoot && !(await stat(resolve(updatedAppRoot, 'index.html')).catch(() => null))) {
  throw new Error(`Updated browser app wwwroot with index.html not found: ${updatedAppRoot}`);
}

function withinDirectory(parent, target) {
  const rel = relative(parent, target);
  return rel === '' || (!rel.startsWith(`..${sep}`) && rel !== '..' && !isAbsolute(rel));
}

function acceptedEncodings(header) {
  const qualities = new Map();
  for (const item of (header ?? '').split(',')) {
    const [rawName, ...parameters] = item.trim().toLowerCase().split(';');
    const name = rawName?.trim();
    if (!name) continue;
    const qualityParameter = parameters.map(value => value.trim()).find(value => value.startsWith('q='));
    const quality = qualityParameter === undefined ? 1 : Number(qualityParameter.slice(2));
    qualities.set(name, Number.isFinite(quality) && quality >= 0 && quality <= 1 ? quality : 0);
  }
  return qualities;
}

function encodingQuality(qualities, encoding) {
  if (qualities.has(encoding)) return qualities.get(encoding);
  if (encoding === 'identity') return qualities.get('*') === 0 ? 0 : 1;
  return qualities.get('*') ?? 0;
}

async function containedFile(path, directory) {
  const resolved = await realpath(path).catch(() => null);
  if (!resolved || !withinDirectory(directory, resolved)) return null;
  const info = await stat(resolved).catch(() => null);
  return info?.isFile() ? { path: resolved, info } : null;
}

async function selectRepresentation(file, request, directory) {
  const variants = [];
  for (const [suffix, encoding, priority] of [['.br', 'br', 3], ['.gz', 'gzip', 2]]) {
    const variant = await containedFile(`${file}${suffix}`, directory);
    if (variant) variants.push({ ...variant, encoding, priority });
  }
  const qualities = acceptedEncodings(request.headers['accept-encoding']);
  const originalInfo = await stat(file);
  const candidates = [
    { path: file, encoding: null, priority: 1, info: originalInfo },
    ...variants,
  ].map(candidate => ({ ...candidate, quality: encodingQuality(qualities, candidate.encoding ?? 'identity') }))
    .filter(candidate => candidate.quality > 0)
    .sort((left, right) => right.quality - left.quality || right.priority - left.priority);
  return { representation: candidates[0] ?? null, variesByEncoding: variants.length > 0 };
}

function matchesIfNoneMatch(header, etag) {
  if (!header) return false;
  const opaqueTag = value => value.trim().replace(/^W\//i, '');
  return header.split(',').some(value => value.trim() === '*' || opaqueTag(value) === opaqueTag(etag));
}

function isNotModified(request, etag, lastModified) {
  const ifNoneMatch = request.headers['if-none-match'];
  if (ifNoneMatch !== undefined) return matchesIfNoneMatch(ifNoneMatch, etag);
  const ifModifiedSince = request.headers['if-modified-since'];
  if (typeof ifModifiedSince !== 'string') return false;
  const since = Date.parse(ifModifiedSince);
  return Number.isFinite(since) && Math.floor(lastModified.getTime() / 1000) <= Math.floor(since / 1000);
}

let fontRequestCount = 0;
const fontRequestPaths = new Map();
const server = createServer(async (request, response) => {
  try {
    const parsedUrl = new URL(request.url ?? '/', 'http://localhost');
    const rawPath = parsedUrl.pathname;
    if (rawPath === '/__e2e__/release' && request.method === 'POST') {
      if (!updatedAppRoot) {
        response.writeHead(404, { 'cache-control': 'no-store' }).end('No updated app artifact is configured.');
        return;
      }
      const variant = parsedUrl.searchParams.get('variant');
      if (variant === 'updated') appRoot = updatedAppRoot;
      else if (variant === 'primary') appRoot = primaryAppRoot;
      else {
        response.writeHead(400, { 'cache-control': 'no-store' }).end('Unknown app variant.');
        return;
      }
      response.writeHead(204, { 'cache-control': 'no-store' }).end();
      return;
    }
    if (rawPath === '/__e2e__/requests' && request.method === 'GET') {
      response.writeHead(200, { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store' })
        .end(JSON.stringify({ fontRequests: fontRequestCount, byPath: Object.fromEntries(fontRequestPaths) }));
      return;
    }
    if (rawPath === '/__e2e__/requests/reset' && request.method === 'POST') {
      fontRequestCount = 0;
      fontRequestPaths.clear();
      response.writeHead(204, { 'cache-control': 'no-store' }).end();
      return;
    }

    if (request.method !== 'GET' && request.method !== 'HEAD') {
      response.writeHead(405, { allow: 'GET, HEAD', 'cache-control': 'no-store' }).end('Method not allowed');
      return;
    }

    const decoded = decodeURIComponent(rawPath);
    if (decoded.includes('\0') || decoded.split('/').includes('..')) {
      response.writeHead(404).end('Not found');
      return;
    }

    if (basePath !== '/' && (decoded === basePath.slice(0, -1) || decoded === '/')) {
      response.writeHead(302, { location: basePath }).end();
      return;
    }
    if (!decoded.startsWith(basePath)) {
      response.writeHead(404).end('Not found');
      return;
    }

    const relativePath = decoded.slice(basePath.length);
    if (relativePath.startsWith('fonts/') && /\.(?:ttf|otf)$/i.test(relativePath)) {
      fontRequestCount += 1;
      fontRequestPaths.set(relativePath, (fontRequestPaths.get(relativePath) ?? 0) + 1);
    }

    const candidate = resolve(appRoot, relativePath || 'index.html');
    let file = await realpath(candidate).catch(() => null);
    if (file && (await stat(file)).isDirectory()) file = await realpath(resolve(file, 'index.html')).catch(() => null);
    const allowedAppRoot = appRoot === primaryAppRoot
      ? !root || withinDirectory(root, appRoot)
      : appRoot === updatedAppRoot && updatedAppRoot !== null;
    if (!file || !withinDirectory(appRoot, file) || !allowedAppRoot || !file.startsWith(`${appRoot}${sep}`)) {
      response.writeHead(404).end('Not found');
      return;
    }
    const { representation, variesByEncoding } = await selectRepresentation(file, request, appRoot);
    if (!representation) {
      response.writeHead(406, variesByEncoding ? { vary: 'Accept-Encoding' } : {}).end('No acceptable representation');
      return;
    }
    const info = representation.info;
    const lastModified = info.mtime;
    const etag = `W/"${info.size.toString(16)}-${Math.floor(info.mtimeMs).toString(16)}-${representation.encoding ?? 'identity'}"`;
    const isHtml = extname(file).toLowerCase() === '.html';
    const isFingerprint = fingerprintedAsset.test(relativePath);
    const headers = {
      'content-type': mimeTypes.get(extname(file).toLowerCase()) ?? 'application/octet-stream',
      'content-length': info.size,
      etag,
      'last-modified': lastModified.toUTCString(),
      'cache-control': isFingerprint ? 'public, max-age=31536000, immutable' : 'no-cache',
      'x-content-type-options': 'nosniff',
    };
    if (representation.encoding) headers['content-encoding'] = representation.encoding;
    if (variesByEncoding) headers.vary = 'Accept-Encoding';
    if (isNotModified(request, etag, lastModified)) {
      delete headers['content-length'];
      response.writeHead(304, headers).end();
      return;
    }
    response.writeHead(200, headers);
    if (request.method === 'HEAD') response.end();
    else createReadStream(representation.path).pipe(response);
  } catch (error) {
    response.writeHead(error instanceof URIError ? 400 : 500).end('Request failed');
  }
});

server.listen(port, '127.0.0.1', () => console.log(`Serving ${appRoot} at http://127.0.0.1:${port}${basePath}`));
