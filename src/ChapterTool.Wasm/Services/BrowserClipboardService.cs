using System.Runtime.Versioning;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Contracts.PlatformPorts;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class BrowserClipboardService : IClipboardService
{
    private readonly IBrowserInterop interop;

    public BrowserClipboardService(IBrowserInterop? interop = null) => this.interop = interop ?? new BrowserInterop();

    public async ValueTask<string?> GetTextAsync(CancellationToken cancellationToken)
    {
        var outcome = await InvokeAsync(write: false, value: null, cancellationToken);
        if (outcome == "U")
        {
            throw new LocalizedHostEffectException("Status.Clipboard.ReadUnavailable");
        }

        if (outcome == "D")
        {
            throw new LocalizedHostEffectException("Status.Clipboard.ReadDenied");
        }

        return outcome.Length > 0 && outcome[0] == 'A'
            ? outcome[1..]
            : throw new InvalidDataException("The browser clipboard response is invalid.");
    }

    public async ValueTask SetTextAsync(string value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(value);
        var outcome = await InvokeAsync(write: true, value, cancellationToken);
        if (outcome == "U")
        {
            throw new LocalizedHostEffectException("Status.Clipboard.WriteUnavailable");
        }

        if (outcome == "D")
        {
            throw new LocalizedHostEffectException("Status.Clipboard.WriteDenied");
        }

        if (outcome != "S")
        {
            throw new InvalidDataException("The browser clipboard response is invalid.");
        }
    }

    private async ValueTask<string> InvokeAsync(bool write, string? value, CancellationToken cancellationToken)
    {
        try
        {
            return write
                ? await interop.WriteClipboardTextAsync(value ?? string.Empty, cancellationToken)
                : await interop.ReadClipboardTextAsync(cancellationToken);
        }
        catch (IOException exception)
        {
            throw new LocalizedHostEffectException(
                write ? "Status.Clipboard.WriteUnavailable" : "Status.Clipboard.ReadUnavailable",
                exception);
        }
    }
}
