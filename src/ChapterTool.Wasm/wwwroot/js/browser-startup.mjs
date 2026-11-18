import { parseLayoutSnapshot } from "./browser-layout-observer.mjs";
import { attachFileDrop } from "./browser-file-access.mjs";

const loaderPath = document.querySelector('meta[name="chaptertool-dotnet-loader"]')?.content;
if (!loaderPath) throw new Error('The .NET runtime loader path is missing.');

const { dotnet } = await import(new URL(loaderPath, document.baseURI));
const runtime = await dotnet.create();
const exports = await runtime.getAssemblyExports("ChapterTool.Wasm.dll");
attachFileDrop(
  document.getElementById("out"),
  fileJson => exports.ChapterTool.Wasm.Services.BrowserFileDropBridge.ReceiveDroppedFileAsync(fileJson));
window.chapterToolTestObserver = Object.freeze({
  async readLayout() {
    return parseLayoutSnapshot(
      exports.ChapterTool.Wasm.Services.BrowserLayoutObserver.ReadLayout(),
      window.devicePixelRatio);
  },
});
await runtime.runMain();
