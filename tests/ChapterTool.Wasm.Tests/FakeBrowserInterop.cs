using System.Runtime.Versioning;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
internal sealed class FakeBrowserInterop : IBrowserInterop
{
    public string? PickedFileJson { get; set; }

    public byte[] FileBytes { get; set; } = [];

    public string? SettingsJson { get; set; }

    public string ClipboardReadResult { get; set; } = "U";

    public string ClipboardWriteResult { get; set; } = "U";

    public string FontDescriptorsJson { get; set; } = "[]";

    public bool DisconnectOnPageClean { get; set; }

    public string? DownloadFileName { get; private set; }

    public string? DownloadMediaType { get; private set; }

    public byte[]? DownloadContent { get; private set; }

    public string? SettingsReadKey { get; private set; }

    public string? SettingsWriteKey { get; private set; }

    public int SettingsWriteCount { get; private set; }

    public bool FailSettingsRead { get; set; }

    public bool FailSettingsWrite { get; set; }

    public List<string> Calls { get; } = [];

    public List<bool> DirtyTransitions { get; } = [];

    public List<bool> ReadyTransitions { get; } = [];

    public List<string[]> ShortcutGestureUpdates { get; } = [];

    public List<string> FileIdsReleased { get; } = [];

    public string? LastPickedAccept { get; private set; }

    public int LastReadLimit { get; private set; }

    public string? LastReadFileId { get; private set; }

    public string? LastFontManifestUrl { get; private set; }

    public string? LastFontUrl { get; private set; }

    public string? ClipboardWrittenText { get; private set; }

    public Exception? DownloadException { get; set; }

    public Task<string?> PickFileAsync(string accept, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("pickFile");
        LastPickedAccept = accept;
        return Task.FromResult(PickedFileJson);
    }

    public Task<byte[]> ReadFileBytesAsync(string id, int maxBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("readFileBytes");
        LastReadFileId = id;
        LastReadLimit = maxBytes;
        return Task.FromResult(FileBytes.ToArray());
    }

    public Task ReleaseFileAsync(string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("releaseFile");
        FileIdsReleased.Add(id);
        return Task.CompletedTask;
    }

    public Task ReleaseAllFilesAsync()
    {
        Calls.Add("releaseAllFiles");
        return Task.CompletedTask;
    }

    public Task<string?> ReadSettingsAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("readSettings");
        SettingsReadKey = key;
        return FailSettingsRead
            ? Task.FromException<string?>(new IOException("localStorage read denied"))
            : Task.FromResult(SettingsJson);
    }

    public Task WriteSettingsAsync(string key, string value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("writeSettings");
        SettingsWriteKey = key;
        if (FailSettingsWrite)
        {
            return Task.FromException(new IOException("localStorage write denied"));
        }

        SettingsJson = value;
        SettingsWriteCount++;
        return Task.CompletedTask;
    }

    public Task<string> ReadClipboardTextAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("readClipboardText");
        return Task.FromResult(ClipboardReadResult);
    }

    public Task<string> WriteClipboardTextAsync(string value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("writeClipboardText");
        ClipboardWrittenText = value;
        return Task.FromResult(ClipboardWriteResult);
    }

    public Task DownloadBytesAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("downloadBytes");
        DownloadFileName = fileName;
        DownloadContent = content.ToArray();
        return DownloadException is null ? Task.CompletedTask : Task.FromException(DownloadException);
    }

    public Task DownloadLogAsync(
        string fileName,
        byte[] content,
        string mediaType,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("downloadLog");
        DownloadFileName = fileName;
        DownloadMediaType = mediaType;
        DownloadContent = content.ToArray();
        return DownloadException is null ? Task.CompletedTask : Task.FromException(DownloadException);
    }

    public Task SetPageDirtyAsync(bool dirty, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("setPageDirty");
        DirtyTransitions.Add(dirty);
        return !dirty && DisconnectOnPageClean
            ? Task.FromException(new IOException("The page is unloading."))
            : Task.CompletedTask;
    }

    public Task SetBrowserReadyAsync(bool ready, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("setBrowserReady");
        ReadyTransitions.Add(ready);
        return Task.CompletedTask;
    }

    public Task SetShortcutGesturesAsync(string[] gestures, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("setShortcutGestures");
        ShortcutGestureUpdates.Add(gestures.ToArray());
        return Task.CompletedTask;
    }

    public Task<string> GetReleaseManifestUrlAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("getReleaseManifestUrl");
        return Task.FromResult("fonts/manifest.json");
    }

    public Task<string> GetReleaseFontDescriptorsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("getReleaseFontDescriptors");
        return Task.FromResult(FontDescriptorsJson);
    }

    public Task<byte[]> GetFontBytesAsync(string manifestUrl, string fontUrl, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add("getFontBytes");
        LastFontManifestUrl = manifestUrl;
        LastFontUrl = fontUrl;
        return Task.FromResult(FileBytes.ToArray());
    }
}
