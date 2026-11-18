using System.Runtime.Versioning;

namespace ChapterTool.Wasm.Services;

/// <summary>Loads a manifest-approved browser font as bytes through Cache Storage.</summary>
[SupportedOSPlatform("browser")]
public sealed class BrowserFontByteAdapter
{
    private readonly IBrowserInterop interop;

    public BrowserFontByteAdapter(IBrowserInterop? interop = null) => this.interop = interop ?? new BrowserInterop();

    public async ValueTask<byte[]> ReadAsync(
        string fontUrl,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fontUrl);
        var manifestUrl = await interop.GetReleaseManifestUrlAsync(cancellationToken);
        return await interop.GetFontBytesAsync(manifestUrl, fontUrl, cancellationToken);
    }
}
