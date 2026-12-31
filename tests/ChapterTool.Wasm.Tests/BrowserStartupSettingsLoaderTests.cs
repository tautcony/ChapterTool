using System.Runtime.Versioning;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.Shortcuts;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserStartupSettingsLoaderTests
{
    [Fact]
    public async Task Initial_snapshot_reads_once_without_writing_and_normalizes_browser_language()
    {
        var saved = ChapterToolSettings.Default with
        {
            Application = new AppSettings(
                Language: "ja-JP",
                DefaultSaveFormat: "Xml",
                FrameDisplayMode: "full-precision",
                FrameDecimalPlaces: 5),
            Theme = new ThemeSettings("ayu-dark"),
            Shortcuts = new ShortcutSettings { [ShortcutCatalog.LoadId] = "Ctrl+Alt+L" }
        };
        var interop = new FakeBrowserInterop { SettingsJson = BrowserSettingsCodec.Serialize(saved) };
        await using var store = new BrowserSettingsStore(interop);
        var loader = new BrowserStartupSettingsLoader(store);

        var first = await loader.LoadAsync();
        var second = await loader.LoadAsync();

        Assert.Same(first, second);
        Assert.Equal(1, interop.Calls.Count(call => call == "readSettings"));
        Assert.Equal(0, interop.SettingsWriteCount);
        Assert.Equal("ja-JP", first.Application.Language);
        Assert.Equal("Xml", first.Application.DefaultSaveFormat);
        Assert.Equal("full-precision", first.Application.FrameDisplayMode);
        Assert.Equal("ayu-dark", first.Theme.PresetId);
        Assert.Equal("Ctrl+Alt+L", first.Shortcuts[ShortcutCatalog.LoadId]);
    }

    [Fact]
    public async Task Denied_initial_read_keeps_browser_defaults_available_without_a_write()
    {
        var interop = new FakeBrowserInterop { FailSettingsRead = true };
        await using var store = new BrowserSettingsStore(interop, "ja");
        var errors = new List<Exception>();
        var loader = new BrowserStartupSettingsLoader(store, errors.Add, store.DefaultLanguage);

        var settings = await loader.LoadAsync();

        Assert.Single(errors);
        Assert.Equal("ja-JP", settings.Application.Language);
        Assert.Equal(ChapterTool.Contracts.Configuration.ThemeSettings.Default, settings.Theme);
        Assert.Equal(ChapterTool.Contracts.Configuration.FontSettings.Default, settings.Font);
        Assert.Equal(1, interop.Calls.Count(call => call == "readSettings"));
        Assert.Equal(0, interop.SettingsWriteCount);
    }
}
