import assert from "node:assert/strict";
import test from "node:test";
import {
  fileFromDrop,
  attachFileDrop,
  pickFile,
  readFileBytes,
  releaseFile,
} from "../../src/ChapterTool.Wasm/wwwroot/js/browser-file-access.mjs";

class FakeInput {
  listeners = new Map();
  files = { item: () => null };
  accept = "";
  eventName = "change";

  addEventListener(name, listener) {
    this.listeners.set(name, listener);
  }

  remove() {}

  click() {
    queueMicrotask(() => this.listeners.get(this.eventName)?.());
  }
}

function installDocument(input) {
  globalThis.document = {
    createElement: () => input,
    body: { append: () => {} },
  };
}

function fakeFile(name, bytes) {
  return {
    name,
    size: bytes.byteLength,
    arrayBufferCalls: 0,
    async arrayBuffer() {
      this.arrayBufferCalls++;
      return bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength);
    },
  };
}

test("file input returns an opaque handle and reads bytes as a Uint8Array payload", async () => {
  const input = new FakeInput();
  const file = fakeFile("chapters.txt", Uint8Array.from([0, 255, 1]));
  input.files.item = () => file;
  installDocument(input);

  const handle = await pickFile(".txt,text/plain");

  assert.match(handle.id, /^browser-file-\d+$/);
  assert.equal(handle.name, "chapters.txt");
  assert.equal(handle.length, 3);
  assert.equal(input.accept, ".txt,text/plain");
  assert.deepEqual([...await readFileBytes(handle.id, 3)], [0, 255, 1]);
  assert.equal(file.arrayBufferCalls, 1);
  releaseFile(handle.id);
  await assert.rejects(readFileBytes(handle.id, 3), /no longer available/);
});

test("picker cancel returns no handle and does not turn cancellation into an error", async () => {
  const input = new FakeInput();
  input.eventName = "cancel";
  installDocument(input);

  assert.equal(await pickFile(".lua"), null);
});

test("read checks the declared and actual byte lengths before returning bytes", async () => {
  const input = new FakeInput();
  const oversized = fakeFile("large.txt", new Uint8Array(5));
  input.files.item = () => oversized;
  installDocument(input);
  const handle = await pickFile("");

  await assert.rejects(readFileBytes(handle.id, 4), /input limit/);
  assert.equal(oversized.arrayBufferCalls, 0);
  releaseFile(handle.id);

  const changedAfterMetadata = fakeFile("growing.txt", new Uint8Array(5));
  changedAfterMetadata.size = 3;
  input.files.item = () => changedAfterMetadata;
  const next = await pickFile("");
  await assert.rejects(readFileBytes(next.id, 4), /input limit/);
  assert.equal(changedAfterMetadata.arrayBufferCalls, 1);
  releaseFile(next.id);
});

test("drop returns the first dropped file through the same bounded handle path", async () => {
  const file = fakeFile("dropped.txt", Uint8Array.from([65, 66]));
  const handle = fileFromDrop({ dataTransfer: { files: { item: () => file } } });

  assert.match(handle.id, /^browser-file-\d+$/);
  assert.equal(handle.name, "dropped.txt");
  assert.equal(handle.length, 2);
  assert.deepEqual([...await readFileBytes(handle.id, 2)], [65, 66]);
  releaseFile(handle.id);
});

test("app drop bridge claims one real file, forwards metadata, and leaves other drops alone", async () => {
  const listeners = new Map();
  const root = {
    addEventListener(name, listener, capture) { listeners.set(`${name}:${capture}`, listener); },
    removeEventListener(name, listener, capture) { listeners.delete(`${name}:${capture}`); },
  };
  const file = fakeFile("dropped.txt", Uint8Array.from([65, 66]));
  const forwarded = [];
  const detach = attachFileDrop(root, async json => {
    forwarded.push(JSON.parse(json));
    const handle = forwarded.at(-1);
    assert.deepEqual([...await readFileBytes(handle.id, handle.length)], [65, 66]);
    releaseFile(handle.id);
    return true;
  });
  const nonFile = {
    dataTransfer: { types: ["text/plain"], files: { item: () => null } },
    prevented: false,
    preventDefault() { this.prevented = true; },
  };
  listeners.get("dragover:true")(nonFile);
  assert.equal(nonFile.prevented, false);

  const event = {
    dataTransfer: { types: ["Files"], files: { item: () => file }, dropEffect: "none" },
    prevented: false,
    stopped: false,
    preventDefault() { this.prevented = true; },
    stopImmediatePropagation() { this.stopped = true; },
  };
  listeners.get("dragover:true")(event);
  assert.equal(event.prevented, true);
  assert.equal(event.dataTransfer.dropEffect, "copy");
  event.prevented = false;
  listeners.get("drop:true")(event);
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(event.prevented, true);
  assert.equal(event.stopped, true);
  assert.deepEqual(forwarded.map(({ name, length }) => ({ name, length })), [{ name: "dropped.txt", length: 2 }]);
  await assert.rejects(readFileBytes(forwarded[0].id, 2), /no longer available/);
  detach();
  assert.equal(listeners.size, 0);
});

test("app drop bridge releases a file when the receiver rejects it", async () => {
  const listeners = new Map();
  const root = {
    addEventListener(name, listener, capture) { listeners.set(`${name}:${capture}`, listener); },
    removeEventListener(name, listener, capture) { listeners.delete(`${name}:${capture}`); },
  };
  const file = fakeFile("rejected.txt", Uint8Array.from([1]));
  let handle;
  attachFileDrop(root, json => { handle = JSON.parse(json); return false; });
  listeners.get("drop:true")({
    dataTransfer: { types: ["Files"], files: { item: () => file } },
    preventDefault() {},
    stopImmediatePropagation() {},
  });
  await new Promise(resolve => setImmediate(resolve));
  await assert.rejects(readFileBytes(handle.id, 1), /no longer available/);
});
