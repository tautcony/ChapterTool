import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtemp, mkdir, readFile, rm, symlink, writeFile } from 'node:fs/promises';
import { createServer, request as httpRequest } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { brotliCompressSync, brotliDecompressSync, gunzipSync, gzipSync } from 'node:zlib';
import test, { after, before } from 'node:test';
import { fileURLToPath } from 'node:url';

const serverScript = fileURLToPath(new URL('./serve-published.mjs', import.meta.url));
const basePath = '/ChapterTool/';
let siteRoot;
let port;
let child;

async function freePort() {
  const socket = createServer();
  socket.listen(0, '127.0.0.1');
  await once(socket, 'listening');
  const address = socket.address();
  if (!address || typeof address === 'string') throw new Error('Could not reserve a test port.');
  await new Promise((resolveClose, rejectClose) => socket.close(error => error ? rejectClose(error) : resolveClose()));
  return address.port;
}

async function get(path, headers = {}, method = 'GET') {
  return new Promise((resolveResponse, rejectResponse) => {
    const outgoing = httpRequest({ host: '127.0.0.1', port, path, method, headers }, response => {
      const chunks = [];
      response.on('data', chunk => chunks.push(chunk));
      response.on('end', () => resolveResponse({
        status: response.statusCode,
        headers: response.headers,
        body: Buffer.concat(chunks),
      }));
    });
    outgoing.on('error', rejectResponse);
    outgoing.end();
  });
}

before(async () => {
  siteRoot = await mkdtemp(join(tmpdir(), 'chaptertool-published-server-'));
  const appRoot = join(siteRoot, 'ChapterTool');
  const frameworkRoot = join(appRoot, '_framework');
  await mkdir(frameworkRoot, { recursive: true });

  const html = Buffer.from('<!doctype html><base href="/ChapterTool/"><meta name="chaptertool-dotnet-loader" content="_framework/dotnet.abcdefghij.js" /><main>app</main>');
  const startup = Buffer.from('export const startup = true;');
  const wasm = Buffer.from('prepared-wasm-representation');
  await writeFile(join(appRoot, 'index.html'), html);
  await writeFile(join(appRoot, 'index.html.br'), brotliCompressSync(html));
  await writeFile(join(appRoot, 'index.html.gz'), gzipSync(html));
  await mkdir(join(appRoot, 'js'));
  await writeFile(join(appRoot, 'js', 'startup.abcdefghij.mjs'), startup);
  await writeFile(join(appRoot, 'js', 'startup.abcdefghij.mjs.br'), brotliCompressSync(startup));
  await writeFile(join(frameworkRoot, 'dotnet.abcdefghij.js'), 'export {};');
  await writeFile(join(appRoot, '_framework', 'native.abcdefghij.wasm'), wasm);
  await writeFile(join(frameworkRoot, 'native.abcdefghij.wasm.br'), brotliCompressSync(wasm));
  await writeFile(join(frameworkRoot, 'native.abcdefghij.wasm.gz'), gzipSync(wasm));

  const outside = join(siteRoot, 'outside.txt');
  await writeFile(outside, 'outside');
  await symlink(outside, join(appRoot, 'outside-link.txt'));

  port = await freePort();
  child = spawn(process.execPath, [serverScript, '--app-root', appRoot, '--port', String(port)], { stdio: ['ignore', 'pipe', 'pipe'] });
  let startupOutput = '';
  child.stdout.setEncoding('utf8').on('data', value => { startupOutput += value; });
  child.stderr.setEncoding('utf8').on('data', value => { startupOutput += value; });
  const readyAt = Date.now() + 5_000;
  while (!startupOutput.includes(`http://127.0.0.1:${port}${basePath}`)) {
    if (child.exitCode !== null) throw new Error(`Published server exited before listening: ${startupOutput}`);
    if (Date.now() >= readyAt) throw new Error(`Published server did not start in time: ${startupOutput}`);
    await new Promise(resolveWait => setTimeout(resolveWait, 10));
  }
});

after(async () => {
  if (child && child.exitCode === null) {
    child.kill('SIGTERM');
    await once(child, 'exit');
  }
  if (siteRoot) await rm(siteRoot, { recursive: true, force: true });
});

test('published server negotiates Brotli, gzip, and identity with representation metadata', async () => {
  const path = `${basePath}_framework/native.abcdefghij.wasm`;
  const original = await readFile(join(siteRoot, 'ChapterTool', '_framework', 'native.abcdefghij.wasm'));
  const brotli = await readFile(join(siteRoot, 'ChapterTool', '_framework', 'native.abcdefghij.wasm.br'));
  const gzip = await readFile(join(siteRoot, 'ChapterTool', '_framework', 'native.abcdefghij.wasm.gz'));

  const brotliResponse = await get(path, { 'accept-encoding': 'gzip;q=0.8, br;q=1' });
  assert.equal(brotliResponse.status, 200);
  assert.equal(brotliResponse.headers['content-type'], 'application/wasm');
  assert.equal(brotliResponse.headers['content-encoding'], 'br');
  assert.equal(brotliResponse.headers['content-length'], String(brotli.length));
  assert.equal(brotliResponse.headers.vary, 'Accept-Encoding');
  assert.equal(brotliResponse.headers['cache-control'], 'public, max-age=31536000, immutable');
  assert.deepEqual(brotliResponse.body, brotli);

  const gzipResponse = await get(path, { 'accept-encoding': 'br;q=0.2, gzip;q=0.9, identity;q=0.1' });
  assert.equal(gzipResponse.headers['content-encoding'], 'gzip');
  assert.equal(gzipResponse.headers['content-length'], String(gzip.length));
  assert.deepEqual(gzipResponse.body, gzip);

  const identityResponse = await get(path, { 'accept-encoding': 'br;q=0, gzip;q=0, identity;q=1' });
  assert.equal(identityResponse.status, 200);
  assert.equal(identityResponse.headers['content-encoding'], undefined);
  assert.equal(identityResponse.headers['content-length'], String(original.length));
  assert.deepEqual(identityResponse.body, original);

  const unacceptable = await get(path, { 'accept-encoding': 'br;q=0, gzip;q=0, identity;q=0' });
  assert.equal(unacceptable.status, 406);
});

test('entry HTML revalidates through ETag and Last-Modified for compressed and identity forms', async () => {
  const html = await readFile(join(siteRoot, 'ChapterTool', 'index.html'));
  const brotli = await readFile(join(siteRoot, 'ChapterTool', 'index.html.br'));
  const gzip = await readFile(join(siteRoot, 'ChapterTool', 'index.html.gz'));
  const loaderFrom = body => /<meta\s+name="chaptertool-dotnet-loader"\s+content="([^"]+)"/i.exec(body.toString('utf8'))?.[1];
  const decodedBody = response => response.headers['content-encoding'] === 'br'
    ? brotliDecompressSync(response.body)
    : response.headers['content-encoding'] === 'gzip' ? gunzipSync(response.body) : response.body;
  const expectedLoader = loaderFrom(html);
  assert.equal(expectedLoader, '_framework/dotnet.abcdefghij.js');
  const first = await get(basePath, { 'accept-encoding': 'br' });
  assert.equal(first.status, 200);
  assert.equal(first.headers['content-type'], 'text/html; charset=utf-8');
  assert.equal(first.headers['content-encoding'], 'br');
  assert.equal(first.headers['content-length'], String(brotli.length));
  assert.equal(first.headers.vary, 'Accept-Encoding');
  assert.equal(first.headers['cache-control'], 'no-cache');
  assert.ok(first.headers.etag);
  assert.ok(first.headers['last-modified']);
  assert.deepEqual(first.body, brotli);
  assert.equal(loaderFrom(decodedBody(first)), expectedLoader);

  const compressedGzip = await get(basePath, { 'accept-encoding': 'gzip, identity;q=0' });
  assert.equal(compressedGzip.headers['content-encoding'], 'gzip');
  assert.equal(compressedGzip.headers['content-length'], String(gzip.length));
  assert.deepEqual(compressedGzip.body, gzip);
  assert.equal(loaderFrom(decodedBody(compressedGzip)), expectedLoader);

  const byTag = await get(basePath, { 'accept-encoding': 'br', 'if-none-match': first.headers.etag });
  assert.equal(byTag.status, 304);
  assert.equal(byTag.headers.etag, first.headers.etag);
  assert.equal(byTag.headers['content-length'], undefined);
  assert.equal(byTag.body.length, 0);

  const byDate = await get(basePath, { 'if-modified-since': first.headers['last-modified'] });
  assert.equal(byDate.status, 304);
  assert.equal(byDate.headers['cache-control'], 'no-cache');

  const identity = await get(basePath);
  assert.equal(identity.headers['content-encoding'], undefined);
  assert.equal(identity.headers['content-length'], String(html.length));
  assert.deepEqual(identity.body, html);
  assert.equal(loaderFrom(identity.body), expectedLoader);
});

test('published server rejects traversal and symlinks that escape the app root', async () => {
  assert.equal((await get(`${basePath}%2e%2e/outside.txt`)).status, 404);
  assert.equal((await get(`${basePath}outside-link.txt`)).status, 404);
});

test('HEAD returns negotiated metadata without a body', async () => {
  const path = `${basePath}_framework/native.abcdefghij.wasm`;
  const response = await get(path, { 'accept-encoding': 'br' }, 'HEAD');
  assert.equal(response.status, 200);
  assert.equal(response.headers['content-encoding'], 'br');
  assert.ok(Number(response.headers['content-length']) > 0);
  assert.equal(response.body.length, 0);
});
