using System.Runtime.Versioning;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class JavaScriptBrowserDownloadPort : IBrowserDownloadPort
{
    private readonly IBrowserInterop interop;

    public JavaScriptBrowserDownloadPort(IBrowserInterop? interop = null) => this.interop = interop ?? new BrowserInterop();

    public ValueTask StartDownloadAsync(
        string fileName,
        byte[] content,
        CancellationToken cancellationToken = default) =>
        new(interop.DownloadBytesAsync(fileName, content, cancellationToken));
}
