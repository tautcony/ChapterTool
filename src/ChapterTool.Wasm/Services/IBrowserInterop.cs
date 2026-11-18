using System.Runtime.Versioning;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public interface IBrowserInterop
{
    Task<string?> PickFileAsync(string accept, CancellationToken cancellationToken);

    Task<byte[]> ReadFileBytesAsync(string id, int maxBytes, CancellationToken cancellationToken);

    Task ReleaseFileAsync(string id, CancellationToken cancellationToken);

    Task ReleaseAllFilesAsync();

    Task<string?> ReadSettingsAsync(string key, CancellationToken cancellationToken);

    Task WriteSettingsAsync(string key, string value, CancellationToken cancellationToken);

    Task<string> ReadClipboardTextAsync(CancellationToken cancellationToken);

    Task<string> WriteClipboardTextAsync(string value, CancellationToken cancellationToken);

    Task DownloadBytesAsync(string fileName, byte[] content, CancellationToken cancellationToken);

    Task DownloadLogAsync(string fileName, byte[] content, string mediaType, CancellationToken cancellationToken);

    Task SetPageDirtyAsync(bool dirty, CancellationToken cancellationToken);

    Task SetBrowserReadyAsync(bool ready, CancellationToken cancellationToken);

    Task SetShortcutGesturesAsync(string[] gestures, CancellationToken cancellationToken);

    Task<string> GetReleaseManifestUrlAsync(CancellationToken cancellationToken);

    Task<string> GetReleaseFontDescriptorsAsync(CancellationToken cancellationToken);

    Task<byte[]> GetFontBytesAsync(string manifestUrl, string fontUrl, CancellationToken cancellationToken);
}
