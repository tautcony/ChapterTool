using System.Runtime.Versioning;
using ChapterTool.Contracts.Shortcuts;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class WasmShortcutMappingTests
{
    [Fact]
    public void BrowserBindingsAreDerivedFromTheActiveSharedMapping()
    {
        var settings = new ShortcutSettings
        {
            [ShortcutCatalog.SaveId] = "Ctrl+X",
            [ShortcutCatalog.LoadId] = string.Empty
        };
        var mapping = ShortcutMapping.Resolve(settings);
        var bindings = WasmShortcuts.Bindings(settings);

        Assert.Equal(ShortcutCatalog.SaveId, bindings["Ctrl+X"]);
        Assert.Equal(ShortcutCatalog.SaveId, bindings["Meta+S"]);
        Assert.False(bindings.ContainsKey("Ctrl+S"));
        Assert.False(bindings.ContainsKey("Ctrl+O"));
        Assert.Equal(ShortcutCatalog.SaveId, mapping.ActionForGesture("Ctrl+X"));
        Assert.Equal(ShortcutCatalog.LoadId, ShortcutMapping.Default.ActionForGesture("Ctrl+O"));
    }

    [Theory]
    [InlineData("Ctrl+W")]
    [InlineData("Ctrl+T")]
    [InlineData("Ctrl+N")]
    [InlineData("Ctrl+Shift+T")]
    [InlineData("Meta+W")]
    [InlineData("Meta+T")]
    [InlineData("Meta+N")]
    [InlineData("Meta+Shift+T")]
    public void BrowserReservedGesturesCannotBeDeliveredAsUserShortcuts(string gesture)
    {
        Assert.False(WasmShortcuts.IsSupported(gesture));
    }

    [Fact]
    public void AppOnlyRefreshGestureCannotConflictWithAnEditableShortcut()
    {
        var settings = ShortcutSettings.Normalize(null);
        settings[ShortcutCatalog.SaveId] = "F9";

        Assert.Contains(ShortcutCatalog.SaveId, WasmShortcuts.InvalidActions(settings));
    }
}
