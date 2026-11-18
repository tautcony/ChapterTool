using System.Runtime.Versioning;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Wasm.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserHostEffectsTests
{
    [Fact]
    public async Task Browser_clipboard_adapter_reads_writes_and_maps_denied_or_unavailable_results()
    {
        var interop = new FakeBrowserInterop { ClipboardReadResult = "Afrom browser" };
        var clipboard = new BrowserClipboardService(interop);

        Assert.Equal("from browser", await clipboard.GetTextAsync(CancellationToken.None));
        interop.ClipboardWriteResult = "S";
        await clipboard.SetTextAsync("copy this", CancellationToken.None);
        Assert.Equal("copy this", interop.ClipboardWrittenText);

        interop.ClipboardReadResult = "D";
        var readDenied = await Assert.ThrowsAsync<LocalizedHostEffectException>(
            async () => await clipboard.GetTextAsync(CancellationToken.None));
        Assert.Equal("Status.Clipboard.ReadDenied", readDenied.ResourceKey);

        interop.ClipboardReadResult = "U";
        var readUnavailable = await Assert.ThrowsAsync<LocalizedHostEffectException>(
            async () => await clipboard.GetTextAsync(CancellationToken.None));
        Assert.Equal("Status.Clipboard.ReadUnavailable", readUnavailable.ResourceKey);

        interop.ClipboardWriteResult = "D";
        var writeDenied = await Assert.ThrowsAsync<LocalizedHostEffectException>(
            async () => await clipboard.SetTextAsync("copy this", CancellationToken.None));
        Assert.Equal("Status.Clipboard.WriteDenied", writeDenied.ResourceKey);
    }

    [Fact]
    public void Browser_host_effects_register_browser_capabilities_and_only_unavailable_desktop_effects()
    {
        var services = new ServiceCollection();
        services.AddBrowserHostEffects();
        using var provider = services.BuildServiceProvider();

        var capabilities = provider.GetRequiredService<IRuntimeCapabilities>();
        Assert.Equal(BrowserHostEffects.Capabilities, capabilities);
        Assert.True(capabilities.CanReadClipboard);
        Assert.True(capabilities.CanWriteClipboard);
        Assert.False(capabilities.CanConfigureExternalTools);
        Assert.False(capabilities.CanRunExternalProcesses);
        Assert.False(capabilities.CanOpenLocalPaths);
        Assert.IsType<UnavailableShellService>(provider.GetRequiredService<IShellService>());
        Assert.IsType<UnavailableExternalToolLocator>(provider.GetRequiredService<IExternalToolLocator>());
        Assert.IsType<UnavailableFontFamilyCatalog>(provider.GetRequiredService<IFontFamilyCatalog>());
        Assert.Contains(services, service => service.ServiceType == typeof(IClipboardService)
            && service.ImplementationType == typeof(BrowserClipboardService));

        var referencedAssemblies = typeof(BrowserHostEffects).Assembly.GetReferencedAssemblies()
            .Select(static assembly => assembly.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain("ChapterTool.Avalonia", referencedAssemblies);
        Assert.DoesNotContain("ChapterTool.Infrastructure", referencedAssemblies);
        Assert.DoesNotContain("ChapterTool", referencedAssemblies);
    }

}
