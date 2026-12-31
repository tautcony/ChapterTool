using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace ChapterTool.Wasm.Services;

/// <summary>Connects the WebAssembly host to JavaScript browser services.</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserInterop : IBrowserInterop
{
    private const string ModuleName = "ChapterToolInterop";
    private static readonly object Gate = new();
    private static Task? initialization;

    public static Task InitializeAsync()
    {
        lock (Gate)
        {
            return initialization ??= JSHost.ImportAsync(ModuleName, "../js/browser-interop.mjs");
        }
    }

    [JSImport("getBrowserLanguage", ModuleName)]
    internal static partial string GetBrowserLanguage();

    [JSImport("setDocumentLanguage", ModuleName)]
    internal static partial void SetDocumentLanguage(string language);

    public Task<string?> PickFileAsync(string accept, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            return await PickFileCoreAsync(accept).WaitAsync(cancellationToken);
        });

    public Task<byte[]> ReadFileBytesAsync(string id, int maxBytes, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            using var bytes = await ReadFileBytesObjectAsync(id, maxBytes);
            cancellationToken.ThrowIfCancellationRequested();
            return CopyBytesCore(bytes);
        });

    public Task ReleaseFileAsync(string id, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            await ReleaseFileCoreAsync(id).WaitAsync(cancellationToken);
        });

    public Task ReleaseAllFilesAsync() => InvokeAsync(async () =>
    {
        await InitializeAsync();
        await ReleaseAllFilesCoreAsync();
    });

    public Task<string?> ReadSettingsAsync(string key, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            return await ReadSettingsCoreAsync(key).WaitAsync(cancellationToken);
        });

    public Task WriteSettingsAsync(string key, string value, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            await WriteSettingsCoreAsync(key, value).WaitAsync(cancellationToken);
        });

    public Task<string> ReadClipboardTextAsync(CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            return await ReadClipboardTextCoreAsync().WaitAsync(cancellationToken);
        });

    public Task<string> WriteClipboardTextAsync(string value, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            return await WriteClipboardTextCoreAsync(value).WaitAsync(cancellationToken);
        });

    public Task DownloadBytesAsync(string fileName, byte[] content, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            await DownloadBytesCoreAsync(fileName, content).WaitAsync(cancellationToken);
        });

    public Task DownloadLogAsync(
        string fileName,
        byte[] content,
        string mediaType,
        CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            await DownloadLogCoreAsync(fileName, content, mediaType).WaitAsync(cancellationToken);
        });

    public Task SetPageDirtyAsync(bool dirty, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            await SetPageDirtyCoreAsync(dirty).WaitAsync(cancellationToken);
        });

    public Task SetBrowserReadyAsync(bool ready, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            await SetBrowserReadyCoreAsync(ready).WaitAsync(cancellationToken);
        });

    public Task RecordRequiredFontMetricsAsync(
        double byteLoadMilliseconds,
        double typefaceDecodeMilliseconds,
        double registrationMilliseconds,
        int byteCount,
        int faceCount) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync();
            await RecordRequiredFontMetricsCoreAsync(
                byteLoadMilliseconds,
                typefaceDecodeMilliseconds,
                registrationMilliseconds,
                byteCount,
                faceCount);
        });

    public Task SetShortcutGesturesAsync(string[] gestures, CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            await SetShortcutGesturesCoreAsync(gestures).WaitAsync(cancellationToken);
        });

    public Task<string> GetReleaseManifestUrlAsync(CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            return await GetReleaseManifestUrlCoreAsync().WaitAsync(cancellationToken);
        });

    public Task<string> GetReleaseFontDescriptorsAsync(CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            return await GetReleaseFontDescriptorsCoreAsync().WaitAsync(cancellationToken);
        });

    public Task<byte[]> GetFontBytesAsync(
        string manifestUrl,
        string fontUrl,
        CancellationToken cancellationToken) =>
        InvokeAsync(async () =>
        {
            await InitializeAsync().WaitAsync(cancellationToken);
            using var bytes = await GetFontBytesObjectAsync(manifestUrl, fontUrl);
            cancellationToken.ThrowIfCancellationRequested();
            return CopyBytesCore(bytes);
        });

    private static async Task InvokeAsync(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (JSException exception)
        {
            throw new IOException("The browser operation failed.", exception);
        }
    }

    private static async Task<TResult> InvokeAsync<TResult>(Func<Task<TResult>> operation)
    {
        try
        {
            return await operation();
        }
        catch (JSException exception)
        {
            throw new IOException("The browser operation failed.", exception);
        }
    }

    [JSImport("pickFileJson", ModuleName)]
    private static partial Task<string?> PickFileCoreAsync(string accept);

    [JSImport("readFileBytes", ModuleName)]
    private static partial Task<JSObject> ReadFileBytesObjectAsync(string id, int maxBytes);

    [JSImport("releaseFile", ModuleName)]
    private static partial Task ReleaseFileCoreAsync(string id);

    [JSImport("releaseAllFiles", ModuleName)]
    private static partial Task ReleaseAllFilesCoreAsync();

    [JSImport("readSettings", ModuleName)]
    private static partial Task<string?> ReadSettingsCoreAsync(string key);

    [JSImport("writeSettings", ModuleName)]
    private static partial Task WriteSettingsCoreAsync(string key, string value);

    [JSImport("readClipboardText", ModuleName)]
    private static partial Task<string> ReadClipboardTextCoreAsync();

    [JSImport("writeClipboardText", ModuleName)]
    private static partial Task<string> WriteClipboardTextCoreAsync(string value);

    [JSImport("downloadBytes", ModuleName)]
    private static partial Task DownloadBytesCoreAsync(
        string fileName,
        [JSMarshalAs<JSType.Array<JSType.Number>>] byte[] content);

    [JSImport("downloadLog", ModuleName)]
    private static partial Task DownloadLogCoreAsync(
        string fileName,
        [JSMarshalAs<JSType.Array<JSType.Number>>] byte[] content,
        string mediaType);

    [JSImport("setPageDirty", ModuleName)]
    private static partial Task SetPageDirtyCoreAsync(bool dirty);

    [JSImport("setBrowserReady", ModuleName)]
    private static partial Task SetBrowserReadyCoreAsync(bool ready);

    [JSImport("recordRequiredFontMetrics", ModuleName)]
    private static partial Task RecordRequiredFontMetricsCoreAsync(
        double byteLoadMilliseconds,
        double typefaceDecodeMilliseconds,
        double registrationMilliseconds,
        int byteCount,
        int faceCount);

    [JSImport("setShortcutGestures", ModuleName)]
    private static partial Task SetShortcutGesturesCoreAsync(
        [JSMarshalAs<JSType.Array<JSType.String>>] string[] gestures);

    [JSImport("getReleaseManifestUrl", ModuleName)]
    private static partial Task<string> GetReleaseManifestUrlCoreAsync();

    [JSImport("getReleaseFontDescriptors", ModuleName)]
    private static partial Task<string> GetReleaseFontDescriptorsCoreAsync();

    [JSImport("getFontBytes", ModuleName)]
    private static partial Task<JSObject> GetFontBytesObjectAsync(string manifestUrl, string fontUrl);

    [JSImport("copyBytes", ModuleName)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    private static partial byte[] CopyBytesCore(JSObject bytes);
}
