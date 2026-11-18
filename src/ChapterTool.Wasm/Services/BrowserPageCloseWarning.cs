using System.Runtime.Versioning;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class BrowserPageCloseWarning : IAsyncDisposable
{
    private readonly IBrowserInterop interop;
    private bool currentDirtyState;
    private bool disposed;

    public BrowserPageCloseWarning(IBrowserInterop? interop = null) => this.interop = interop ?? new BrowserInterop();

    public async ValueTask SetDirtyAsync(bool isDirty, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (currentDirtyState == isDirty)
        {
            return;
        }

        await interop.SetPageDirtyAsync(isDirty, cancellationToken);
        currentDirtyState = isDirty;
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        try
        {
            await interop.SetPageDirtyAsync(false, CancellationToken.None);
        }
        catch (IOException)
        {
            // The browser page may already be unloading.
        }
    }
}
