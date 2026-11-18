const files = new Map();
let nextId = 0;

function retain(file) {
  if (!file) return null;
  const id = `browser-file-${++nextId}`;
  files.set(id, file);
  return { id, name: file.name || "selected-file", length: file.size };
}

export function pickFile(accept = "") {
  return new Promise((resolve, reject) => {
    const input = document.createElement("input");
    input.type = "file";
    input.hidden = true;
    if (accept) input.accept = accept;

    let settled = false;
    const finish = (file) => {
      if (settled) return;
      settled = true;
      input.remove();
      resolve(retain(file));
    };

    input.addEventListener("change", () => finish(input.files?.item(0) ?? null), { once: true });
    input.addEventListener("cancel", () => finish(null), { once: true });
    input.addEventListener("error", () => {
      if (settled) return;
      settled = true;
      input.remove();
      reject(new Error("The browser could not open the file picker."));
    }, { once: true });

    document.body.append(input);
    try {
      input.click();
    } catch (error) {
      settled = true;
      input.remove();
      reject(error);
    }
  });
}

export function fileFromDrop(dropEvent) {
  const file = dropEvent?.dataTransfer?.files?.item(0) ?? null;
  return retain(file);
}

export function attachFileDrop(root, onFile) {
  if (!root || typeof onFile !== "function") return () => {};

  const hasFiles = (event) => Array.from(event.dataTransfer?.types ?? []).includes("Files");
  const onDragOver = (event) => {
    if (!hasFiles(event)) return;
    event.preventDefault();
    if (event.dataTransfer) event.dataTransfer.dropEffect = "copy";
  };
  const onDrop = (event) => {
    if (!hasFiles(event)) return;
    const handle = fileFromDrop(event);
    if (!handle) return;

    event.preventDefault();
    event.stopImmediatePropagation();
    Promise.resolve(onFile(JSON.stringify(handle)))
      .then(accepted => {
        if (accepted !== true) releaseFile(handle.id);
      })
      .catch(() => releaseFile(handle.id));
  };

  root.addEventListener("dragover", onDragOver, true);
  root.addEventListener("drop", onDrop, true);
  return () => {
    root.removeEventListener("dragover", onDragOver, true);
    root.removeEventListener("drop", onDrop, true);
  };
}

export async function readFileBytes(id, maxBytes) {
  const file = files.get(id);
  if (!file) throw new Error("The selected browser file is no longer available.");
  if (!Number.isSafeInteger(maxBytes) || maxBytes < 0 || file.size <= 0 || file.size > maxBytes) {
    throw new Error("The selected browser file is empty or exceeds the input limit.");
  }

  const buffer = await file.arrayBuffer();
  if (buffer.byteLength === 0 || buffer.byteLength > maxBytes) {
    throw new Error("The selected browser file is empty or exceeds the input limit.");
  }
  return new Uint8Array(buffer);
}

export function releaseFile(id) {
  files.delete(id);
}

export function releaseAllFiles() {
  files.clear();
}
