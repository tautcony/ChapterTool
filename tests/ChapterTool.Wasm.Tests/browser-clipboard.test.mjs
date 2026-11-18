import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { readText, writeText } from '../../src/ChapterTool.Wasm/wwwroot/js/browser-clipboard.mjs';

const originalSecureContext = Object.getOwnPropertyDescriptor(globalThis, 'isSecureContext');
const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, 'navigator');

afterEach(() => {
  if (originalSecureContext) Object.defineProperty(globalThis, 'isSecureContext', originalSecureContext);
  else delete globalThis.isSecureContext;
  if (originalNavigator) Object.defineProperty(globalThis, 'navigator', originalNavigator);
  else delete globalThis.navigator;
});

function setBrowserEnvironment({ secure = true, clipboard } = {}) {
  Object.defineProperty(globalThis, 'isSecureContext', { configurable: true, value: secure });
  Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { clipboard } });
}

test('clipboard module reads and writes through the secure browser API', async () => {
  const written = [];
  setBrowserEnvironment({
    clipboard: {
      readText: async () => 'payload',
      writeText: async text => written.push(text)
    }
  });

  assert.equal(await readText(), 'Apayload');
  assert.equal(await writeText('copied'), 'S');
  assert.deepEqual(written, ['copied']);
});

test('clipboard module reports denied permissions separately from unavailable APIs', async () => {
  const denied = () => Object.assign(new Error('permission denied'), { name: 'NotAllowedError' });
  setBrowserEnvironment({ clipboard: { readText: async () => { throw denied(); }, writeText: async () => { throw denied(); } } });

  assert.equal(await readText(), 'D');
  assert.equal(await writeText('copied'), 'D');

  setBrowserEnvironment({ secure: false, clipboard: { readText: async () => '', writeText: async () => {} } });
  assert.equal(await readText(), 'U');
  assert.equal(await writeText('copied'), 'U');
});
