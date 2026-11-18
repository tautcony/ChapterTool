using Avalonia;
using Avalonia.Browser;
using System.Runtime.InteropServices.JavaScript;

namespace Probe;

internal static class Program
{
    public static async Task Main()
    {
        Optris.Icons.Avalonia.IconProvider.Current.Register<Optris.Icons.Avalonia.FontAwesome.FontAwesomeIconProvider>();
        await JSHost.ImportAsync("probe", "../bridge.js");
        await AppBuilder.Configure<App>().With(new Avalonia.Media.FontManagerOptions { DefaultFamilyName = "avares://ChapterTool.Avalonia.UI/Assets/Fonts/Iosevka-Regular.ttf#Iosevka" }).StartBrowserAppAsync("out", new BrowserPlatformOptions { RenderingMode = new[] { Bridge.RenderingMode() == "software" ? BrowserRenderingMode.Software2D : BrowserRenderingMode.WebGL2 } });
    }
}
