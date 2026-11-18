using System.Runtime.Versioning;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Contracts.PlatformPorts;
using Microsoft.Extensions.DependencyInjection;

namespace ChapterTool.Wasm.Services;

public static class BrowserHostEffects
{
    public static RuntimeCapabilities Capabilities { get; } = new(
        RuntimeSourceMode.BufferedPortable,
        RuntimeOutputMode.BrowserDownload,
        RuntimeSecondarySurfaceMode.InView,
        CanReadClipboard: true,
        CanWriteClipboard: true,
        CanConfigureExternalTools: false,
        CanRunExternalProcesses: false,
        CanOpenLocalPaths: false)
    {
        CanChangeUiLanguage = false
    };

    [SupportedOSPlatform("browser")]
    public static IServiceCollection AddBrowserHostEffects(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IClipboardService, BrowserClipboardService>();
        services.AddSingleton<IShellService, UnavailableShellService>();
        services.AddSingleton<IExternalToolLocator, UnavailableExternalToolLocator>();
        services.AddSingleton<IFontFamilyCatalog, UnavailableFontFamilyCatalog>();
        services.AddSingleton<IRuntimeCapabilities>(Capabilities);
        return services;
    }
}
