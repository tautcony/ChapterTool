using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using Optris.Icons.Avalonia;
using Optris.Icons.Avalonia.FontAwesome;

namespace ChapterTool.Wasm;

[SupportedOSPlatform("browser")]
internal static class Program
{
    public static async Task Main()
    {
        IconProvider.Current.Register<FontAwesomeIconProvider>();
        await Services.BrowserInterop.InitializeAsync();
        var fontOptions = new FontManagerOptions();
        Services.BrowserFontCollection.ConfigureFontManagerOptions(fontOptions, "en-US");
        await AppBuilder.Configure<App>()
            .With(fontOptions)
            .StartBrowserAppAsync("out", new BrowserPlatformOptions());
    }
}
