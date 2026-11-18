using System.Runtime.Versioning;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserPageCloseWarningTests
{
    [Fact]
    public async Task DirtyTransitionsRegisterOnceAndRemoveOnCleanOrDisposal()
    {
        var interop = new FakeBrowserInterop();
        await using var warning = new BrowserPageCloseWarning(interop);

        await warning.SetDirtyAsync(false);
        Assert.Empty(interop.DirtyTransitions);

        await warning.SetDirtyAsync(true);
        await warning.SetDirtyAsync(true);
        Assert.Equal([true], interop.DirtyTransitions);

        await warning.SetDirtyAsync(false);
        Assert.Equal([true, false], interop.DirtyTransitions);

        await warning.SetDirtyAsync(true);
        await warning.DisposeAsync();
        await warning.DisposeAsync();
        Assert.Equal([true, false, true, false], interop.DirtyTransitions);
    }

    [Fact]
    public async Task DisposalReleasesInteropAfterJavaScriptRuntimeDisconnects()
    {
        var interop = new FakeBrowserInterop { DisconnectOnPageClean = true };
        var warning = new BrowserPageCloseWarning(interop);
        await warning.SetDirtyAsync(true);

        await warning.DisposeAsync();
        await warning.DisposeAsync();

        Assert.Equal([true, false], interop.DirtyTransitions);
        Assert.Equal(2, interop.Calls.Count(call => call == "setPageDirty"));
    }
}
