using ChapterTool.Core.Exporting;

namespace ChapterTool.Wasm.Services;

public interface IBrowserDownloadPort
{
    ValueTask StartDownloadAsync(string fileName, byte[] content, CancellationToken cancellationToken = default);
}

public enum BrowserDownloadState
{
    HandedToBrowser
}

public sealed record BrowserDownloadHandoff(string FileName, int ByteCount, BrowserDownloadState State);

public sealed class BrowserChapterDownloadAdapter(IBrowserDownloadPort downloadPort)
{
    public async ValueTask<BrowserDownloadHandoff> DownloadAsync(
        string fileName,
        string content,
        OutputTextEncoding encoding,
        bool emitBom,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(content);
        cancellationToken.ThrowIfCancellationRequested();

        var outputEncoding = OutputTextEncodings.Create(encoding, emitBom);
        var preamble = outputEncoding.GetPreamble();
        var body = outputEncoding.GetBytes(content);
        var bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);
        await downloadPort.StartDownloadAsync(fileName, bytes, cancellationToken);
        return new BrowserDownloadHandoff(fileName, bytes.Length, BrowserDownloadState.HandedToBrowser);
    }
}
