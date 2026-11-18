# Browser Font Delivery

## Decision

Publish application text fonts as independent static `.ttf` or `.otf` files. Give each file a content-hash URL. Load its bytes and register them with the Avalonia font manager before the shared UI needs them.

Use a small font-only Cache Storage adapter to retain the bytes across application updates. Keep ordinary HTTP caching enabled. If Cache Storage is unavailable, read the same URL through the network. Do not require a Service Worker, a database, or a second UI.

This decision replaces the earlier open comparison between embedding and external delivery. Task 2.4 selects Noto Sans, Iosevka, Noto Sans CJK SC, and Noto Sans CJK JP. The cache mechanism is verified with independent TrueType and OpenType files.

## What External Delivery Changes

Embedded font bytes can already be cached as part of their containing assembly. Embedding is not inherently uncacheable. Its problem here is cache coupling: a change to that assembly changes its published fingerprint and makes its embedded font bytes part of the new download.

An independent font URL changes only when its bytes change. An unrelated UI or host update can retain the existing cached font. Changing `.otf` to `.ttf` is not the source of this benefit. Both formats support independent delivery.

External delivery does not remove the first required font download. It also does not remove font parsing, native font memory, or per-session registration. Subsetting and deferred loading are separate performance decisions.

## Verified Loading API

Avalonia 12.1.4 exposes these public APIs:

- `FontCollectionBase.TryAddGlyphTypeface(Stream, out GlyphTypeface)`
- `FontManager.AddFontCollection(IFontCollection)`
- `FontManagerOptions.DefaultFamilyName`, `FontFallbacks`, and `FontFamilyMappings`

A small `FontCollectionBase` subclass supplies the collection key. After the browser downloads a font, the host passes a readable stream to that collection. It then registers the collection during `ConfigureFonts`, before creating `MainView`.

The experiment registered an external `NotoSans-Regular.ttf` and an external `NotoSansCJKsc-Regular.otf`. The actual shared UI then imported and downloaded chapter text containing `第二章`.

Do not assume that `FontFamily="https://.../font.ttf#Family"` performs the asynchronous download. In the pinned source, `TryAddFontSource` handles resource and file schemes. It does not implement an HTTP loader. CSS `@font-face` and `document.fonts` also do not register a typeface with Avalonia's Skia font manager.

Sources: [font stream registration](https://github.com/AvaloniaUI/Avalonia/blob/12.1.4/src/Avalonia.Base/Media/Fonts/FontCollectionBase.cs), [font manager](https://github.com/AvaloniaUI/Avalonia/blob/12.1.4/src/Avalonia.Base/Media/FontManager.cs).

## Ownership

| Owner | Responsibility |
| --- | --- |
| Shared UI | Canonical font preferences, resource keys, font catalog contract, layout, and text rendering |
| Desktop host | Available system fonts and desktop font resources |
| Browser host | Static font descriptors, download/cache access, registration, and browser font aliases |
| Publish pipeline | Font licenses, content hashes, static files, manifest identity, and retained rollback assets |

Keep saved font preferences independent of file URLs and application versions. Existing canonical names and blank default values remain readable. Browser mappings resolve supported choices to the registered collection. Unsupported desktop family names use the documented browser fallback without rewriting storage during load.

The browser must not publish duplicate text-font copies as both large assembly resources and static files. Existing third-party icon fonts and the small shared shortcut font require a separate resource review. This probe did not remove those package resources.

## Static Asset Contract

Use same-origin URLs below the application base path:

```text
/ChapterTool/fonts/NotoSans-Regular.<content-sha256>.ttf
/ChapterTool/fonts/Iosevka-Regular.<content-sha256>.ttf
/ChapterTool/fonts/NotoSansCJKsc-Regular.<content-sha256>.otf
/ChapterTool/fonts/NotoSansCJKjp-Regular.<content-sha256>.otf
```

Use `/fonts/...` only when the application itself is hosted at the origin root. Resolve URLs from the application base URI. Do not hard-code the domain or discard `/ChapterTool/`.

The build must derive a release-bound font manifest from approved font files. Each descriptor identifies its logical role, internal family name, style, weight, format, URL, byte length, digest, and license. The application must read the descriptor for its own release. A mutable global `latest` manifest must not change the font set of an older running application.

Do not include the application version, deployment timestamp, or a random query string in a font URL. A font-only change produces a new hash URL. Never replace the bytes at an existing hash URL.

Copy font files as static web content. Do not mark the browser copies as `AvaloniaResource` or `EmbeddedResource`. Keep license notices with the published font assets. The desktop host can retain its own embedded packaging where appropriate.

## Loading Sequence

1. Read the saved browser preferences through the corrected production settings codec.
2. Resolve the release's required UI, editor, and content-fallback font descriptors.
3. Look up each descriptor's absolute URL in the font cache. Coalesce concurrent loads for the same URL.
4. Fetch a cache miss. Check the HTTP result, expected length, and digest before using or retaining it.
5. Register the complete required set in one application-owned font collection.
6. Configure default families, fallback order, and canonical-name mappings.
7. Create the shared view and apply saved preferences.
8. Publish readiness after settings, required fonts, shared initialization, and browser event registration complete.

Use one loader instance per browser application composition. Register each face once. Let the font manager own the registered collection for that application session. Release temporary byte buffers and interop references after registration.

The first production implementation must load the required font set before allowing editing. This avoids missing-glyph flashes and negative font-resolution caches in existing rows. A required font failure must show a startup error and Retry. It must not mark a blank or unreadable canvas as ready.

If an optional font selection needs an additional face, load and register it before activating the new preference. A failed optional load must retain the active font and draft and report the failure. Font application must not change chapter content, history, or a reviewed candidate.

Do not add per-glyph network requests or an asynchronous download inside synchronous glyph matching. If later measurements require language packs or subsets, load complete declared resources before the related language or content transition. A UI-only subset must not be presented as full coverage of imported chapter names.

## Cache Policy

### Font-only application cache

Use Cache Storage directly from the window scope. A Service Worker is not required. The verified experiment uses `chaptertool-fonts-v1` as the cache name. Its version identifies the loader policy, not the application build.

Cache keys are absolute content-hash URLs. Cache only approved font descriptors. Do not place chapter data, history, settings, logs, arbitrary URLs, or failed HTTP responses in this cache.

On a valid hit, return the stored bytes without a network request. On a miss, fetch the file and retain a successful validated response. If a cached entry fails validation, remove that entry and try its declared network URL once. Do not loop between the same invalid entry and download.

Cache open, read, and write errors must fall back to direct loading. A quota failure must not prevent a valid downloaded font from being registered. If both cache and network lack a required resource, show the font-load error. Do not repeatedly retry without a user action.

Do not clear this cache on every application deployment. Retain resources needed by the active release and the supported rollback release. Prune older unreferenced font entries after the new required set is successfully available. A cache miss or browser eviction must remain a supported cold-load path.

Cache Storage is best-effort storage. Private mode, eviction, or user clearing can remove it. The application must not require a persistence permission request to use fonts. The cache does not make the whole application an offline application.

Sources: [Cache Storage from window scope](https://developer.mozilla.org/en-US/docs/Web/API/CacheStorage), [storage eviction](https://developer.mozilla.org/en-US/docs/Web/API/Storage_API/Storage_quotas_and_eviction_criteria).

### HTTP and deployment caching

Use correct font MIME types: `font/ttf` and `font/otf`. If the host controls response headers, use a long `max-age` with `immutable` for content-hash files. Keep the entry HTML and current release selection refreshable. HTTP validators provide a useful fallback when an entry needs revalidation.

The deployed site's sampled HTML response currently has `Cache-Control: max-age=600`. Its CSS response has `max-age=86400` and an ETag. These are observations of those exact resources. They do not establish the headers for font files that have not been deployed.

Measure headers and transferred bytes at the canonical HTTPS site after deployment. Do not assume that adding an `_headers` file configures GitHub Pages, or that generated `.br` sidecars are served with `Content-Encoding: br`.

Keep font URLs required by the rollback release available in the deployment artifact. Older cached application code must not lose its font file immediately after a new release changes the font set. Artifact preparation must carry these retained font assets forward.

Do not add a font preload by default. The verified loader uses a fetch operation. A preload with a mismatched destination or credentials mode can cause another request. Add preload only after network evidence shows reuse of the same request.

Source: [HTTP cache directives and immutable URLs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Cache-Control).

## JavaScript Interop Boundary

HTTP loading can use browser `fetch` or the browser-backed `HttpClient`. The Cache Storage path needs a small JavaScript module. Keep that module in the browser host.

The installed .NET 10 interop generator rejected `Task<byte[]>` as an imported return type, including an explicit Promise/Array annotation. The compiled and executed path uses:

```text
JavaScript loadFont(url) -> Promise<Uint8Array>
C# import -> Task<JSObject>
JavaScript fontBytes(value) -> Uint8Array
C# synchronous import -> byte[]
MemoryStream -> TryAddGlyphTypeface -> registered font collection
```

Dispose the temporary `JSObject` after the byte copy. Use typed arrays rather than a base64 string or a JSON number array. Do not convert the bytes into browser filesystem paths.

The prototype proves this boundary. The production adapter still needs cancellation, digest validation, and cache-write failure tests. It does not need a general browser filesystem abstraction.

## Executed Verification

The additional probes use the same production source revision and package versions as `verification.md`. Production source remains unchanged. All new code and browser profiles are local artifacts under [artifacts/avalonia-browser-fonts](../../../artifacts/avalonia-browser-fonts/).

### Separate files and changed application modules

| Item | Bytes | Identity |
| --- | ---: | --- |
| Static TrueType file | 569,208 | `NotoSans-Regular.b85c38ecea8a7cfb.ttf` |
| Static CJK OpenType file | 16,437,364 | `NotoSansCJKsc-Regular.2c76254f6fc379fd.otf` |
| Earlier host with embedded CJK font | 16,483,097 | `Probe.uiq9lna5kz.wasm` |
| External-font host A | 50,453 | `Probe.vi1icz8nm4.wasm` |
| External-font host B | 50,453 | `Probe.qv5j56dt8y.wasm` |
| Font-cache host C | 51,477 | `Probe.djzm8ylm8a.wasm` |
| Font-cache host D | 51,477 | `Probe.np7r0ie04p.wasm` |

A/B and C/D are different compiled host modules. Each pair changes a build marker and its module digest. Its font filenames and font bytes stay identical. This tests an actual application-module update, not only a changed navigation query string.

The module size is not the complete application size. The A/B publish contains 30,703,852 other uncompressed asset bytes and 17,006,572 external font bytes. It adds a Latin font that the earlier embedded experiment did not include. It therefore does not demonstrate a reduction in total cold-download bytes.

### HTTP cache alone

In the ephemeral Chromium profile, the TTF file was reused across pages and A/B builds. Its forced-revalidation case returned 304 with no body. The 16 MB CJK file was downloaded again. In the ephemeral WebKit profile, both files were downloaded again across pages. The test did not establish the cause of Chromium's large-entry behavior.

Keep these results as evidence that `Cache-Control` and separate files alone do not guarantee retention in every browser profile. Do not infer normal Safari behavior from the ephemeral WebKit profile. The Playwright project documents different storage behavior for ephemeral contexts.

Source: [Playwright WebKit cache investigation](https://github.com/microsoft/playwright/issues/41618).

### Font Cache Storage with persistent profiles

The local server used revalidation headers for fonts during these checks. The warm results came from the font Cache Storage path. The server request log confirms zero font requests on a hit.

| Case | Chromium 156 | WebKit 27.2 |
| --- | --- | --- |
| Cold load in a new persistent profile | Two 200 font responses | Two 200 font responses |
| Open another page | Zero font requests | Zero font requests |
| Load changed host D with the same fonts | Zero font requests | Zero font requests |
| Close the browser and reopen the same profile | Zero font requests | Zero font requests |
| Deny Cache Storage access | Two network font responses; UI and download work | Two network font responses; UI and download work |

The cold, changed-application, restart, and denied-cache cases also select a real chapter file and assert the downloaded Chinese chapter name. Loaded-view screenshots are retained separately after the download.

Ephemeral Chromium also passed warm and cross-build Cache Storage checks. Ephemeral WebKit did not retain the entries across pages. The production design treats private or unavailable storage as a network-fallback case.

### Evidence files and commands

- [Compiled font loader](../../../artifacts/avalonia-browser-fonts/probe/Program.cs)
- [Font cache module](../../../artifacts/avalonia-browser-fonts/probe/wwwroot/bridge.js)
- [Artifact identities](../../../artifacts/avalonia-browser-fonts/artifact-comparison.json)
- [Chromium persistent results](../../../artifacts/avalonia-browser-fonts/chromium-persistent-cache-results.json)
- [WebKit persistent results](../../../artifacts/avalonia-browser-fonts/webkit-persistent-cache-results.json)
- [HTTP-only Chromium results](../../../artifacts/avalonia-browser-fonts/chromium-cache-results.json)
- [HTTP-only WebKit results](../../../artifacts/avalonia-browser-fonts/webkit-cache-results.json)
- [Chromium loaded view](../../../artifacts/avalonia-browser-fonts/chromium-font-loaded.png)
- [WebKit loaded view](../../../artifacts/avalonia-browser-fonts/webkit-font-loaded.png)

```bash
node artifacts/avalonia-browser-fonts/server.mjs
node artifacts/avalonia-browser-fonts/cache-check.mjs chromium
node artifacts/avalonia-browser-fonts/cache-check.mjs webkit
node artifacts/avalonia-browser-fonts/persistent-cache-check.mjs chromium
node artifacts/avalonia-browser-fonts/persistent-cache-check.mjs webkit
```

The server uses port 5281 and selects local Release directories A through D. Run the browser commands sequentially because they change that server's selected release and cache policy. The source probe's build marker is currently D. Rebuilding another variant requires the corresponding marker and loading path recorded in the build logs and compiled artifacts. These local files are ignored by Git. They are not a clean-checkout production test harness.

## Task 2.4 Selected Font Set

The browser font set uses four redistributable files. Keep the fonts unchanged and retain each upstream license with the published assets.

| Role | File and internal family | License and source | Bytes | SHA-256 |
| --- | --- | --- | ---: | --- |
| Latin UI | `NotoSans-Regular.ttf` — Noto Sans Regular | SIL Open Font License 1.1; [Noto Sans release](https://github.com/notofonts/latin-greek-cyrillic/releases/download/NotoSans-v2.015/NotoSans-v2.015.zip), [OFL](https://github.com/google/fonts/blob/main/ofl/notosans/OFL.txt) | 569,208 | `b85c38ecea8a7cfb39c24e395a4007474fa5a4fc864f6ee33309eb4948d232d5` |
| Monospace UI and editor | `Iosevka-Regular.ttf` — Iosevka Regular | SIL Open Font License 1.1; [repository license](../../../src/ChapterTool.Avalonia.UI/Assets/Fonts/Iosevka-LICENSE.md) | 12,824 | `9c4fc4a33b56a7ca0acf9a43f5de5dc14957ba04bb2be85a249e1dbefa0e13f7` |
| Simplified Chinese and imported-name fallback | `NotoSansCJKsc-Regular.otf` — Noto Sans CJK SC Regular | SIL Open Font License 1.1; [font file](https://github.com/notofonts/noto-cjk/blob/main/Sans/OTF/SimplifiedChinese/NotoSansCJKsc-Regular.otf), [license](https://github.com/notofonts/noto-cjk/blob/main/Sans/LICENSE) | 16,437,364 | `2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b` |
| Japanese and imported-name fallback | `NotoSansCJKjp-Regular.otf` — Noto Sans CJK JP Regular | SIL Open Font License 1.1; [font file](https://github.com/notofonts/noto-cjk/blob/main/Sans/OTF/Japanese/NotoSansCJKjp-Regular.otf), [license](https://github.com/notofonts/noto-cjk/blob/main/Sans/LICENSE) | 16,467,736 | `68a3fc98800b2a27b371f2fb79991daf3633bd89309d4ffaa6946fd587f375b5` |

The selected files total 33,487,132 bytes (31.94 MiB) before transfer compression. The two CJK faces provide regional glyph forms for the current UI locale and cover imported Chinese or Japanese names. This full cold payload remains subject to the performance limit in task 2.5 and candidate measurement in task 9.12.

Use these fallback orders:

1. Latin interface text: Noto Sans, then the locale-selected CJK family, the other CJK family, and the browser sans-serif fallback.
2. Monospace text and editors: Iosevka, then the locale-selected CJK family, the other CJK family, and the browser monospace fallback.
3. Select Noto Sans CJK SC first for `zh-CN`. Select Noto Sans CJK JP first for `ja-JP`. English uses the browser locale setting; imported names still use both CJK families.

`NotoSans-Regular.ttf` and the SC file match the earlier cache experiment. The JP file was fetched from the official Noto CJK repository. The four browser files and license copies are under the ignored local path `artifacts/avalonia-browser-fonts/candidates/`. Task 7.1 must stage the approved files and license notices in the publish pipeline. The browser must not embed a second copy.

The internal family and style metadata were read from the font files with `fc-scan`. The font byte counts and hashes were computed from the selected files with `wc -c` and `sha256sum`.

Rendered samples passed in Chromium 156 on 2026-10-31. `rendered-font-samples.png` shows English UI strings, Simplified Chinese UI strings, Japanese UI strings, Chinese and Japanese chapter names, and `直 骨 令` in SC and JP faces. The browser loaded all four declared families, reported no page errors, and rendered the samples within a 1280x960 viewport. The sample page and script are local investigation files at `artifacts/avalonia-browser-fonts/candidates/font-preview.html` and `render-samples.mjs`.

The earlier shared `MainView` probe rendered Chinese chapter names after loading the SC face. It also rendered Japanese labels. See [Chinese chapter sample](../../../artifacts/avalonia-browser-fonts/chromium-font-loaded.png) and [Japanese labels](../../../artifacts/avalonia-browser-feasibility/settings-changed.png). The region comparison screenshot supplements those real UI checks. It does not replace production-host acceptance in tasks 8.3, 9.7, and 9.13.

## Remaining Acceptance

- Verify the production browser composition and font aliases with English interface text, imported Unicode names, active editors, previews, and existing rows.
- Test a real font-content update, invalid bytes, cache corruption, quota failure, cancellation, and old-asset retention during rollback.
- Verify the hashed font URLs and actual cache/compression headers on the deployed HTTPS origin.
- Run the font-cache cases in an isolated persistent-profile suite. Keep ordinary functional E2E contexts isolated. Add real Safari and Firefox acceptance.
- Measure cold network, warm network, font decode time, and memory. The cache proof is not a full startup or rendering benchmark.
- Preserve the modal and input cutover gates. Track browser accessibility in `accessibility-follow-up.md`. External font delivery does not resolve that deferred limitation.
