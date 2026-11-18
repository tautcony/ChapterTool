using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using ChapterTool.Avalonia.Composition;
using ChapterTool.Avalonia.Headless.Tests.Headless;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Infrastructure.Configuration;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Avalonia.Headless.Tests.Composition;

[Collection(AvaloniaHeadlessTestCollection.Name)]
[SupportedOSPlatform("browser")]
public sealed class AppCompositionRootFontTests
{
    [AvaloniaFact]
    public void Browser_font_application_uses_registered_default_and_updates_both_ui_resources()
    {
        var application = Application.Current
            ?? throw new InvalidOperationException("Avalonia application was not initialized.");
        var resourceKeys = new[]
        {
            AvaloniaFontApplicationService.UiFontFamilyKey,
            AvaloniaFontApplicationService.MonospaceFontFamilyKey,
            AvaloniaFontApplicationService.ShortcutFontFamilyKey,
            AvaloniaFontApplicationService.DefaultFontFamilyKey,
        };
        var originalResources = resourceKeys
            .Where(application.Resources.ContainsKey)
            .ToDictionary(key => key, key => application.Resources[key]);

        try
        {
            var catalog = new TestFontFamilyCatalog("Noto Sans", "Saved UI");
            var service = new AvaloniaFontApplicationService(
                catalog,
                "Noto Sans",
                BrowserFontCollection.MonospaceFamily,
                BrowserFontCollection.FontFamilyFor);

            service.Apply(new FontSettings(string.Empty, string.Empty));

            Assert.Equal("Noto Sans", ResourceFont(AvaloniaFontApplicationService.UiFontFamilyKey));
            Assert.Equal("Noto Sans", ResourceFont(AvaloniaFontApplicationService.DefaultFontFamilyKey));
            Assert.Equal(BrowserFontCollection.MonospaceFamily, ResourceFont(AvaloniaFontApplicationService.ShortcutFontFamilyKey));
            Assert.NotEqual(FontFamily.Default.Name, ResourceFont(AvaloniaFontApplicationService.DefaultFontFamilyKey));
            Assert.Equal("fonts:chaptertool.browser", ResourceFamily(AvaloniaFontApplicationService.UiFontFamilyKey).Key?.ToString());
            Assert.Equal("fonts:chaptertool.browser", ResourceFamily(AvaloniaFontApplicationService.DefaultFontFamilyKey).Key?.ToString());
            Assert.Equal("fonts:chaptertool.browser", ResourceFamily(AvaloniaFontApplicationService.MonospaceFontFamilyKey).Key?.ToString());
            Assert.Equal("fonts:chaptertool.browser", ResourceFamily(AvaloniaFontApplicationService.ShortcutFontFamilyKey).Key?.ToString());

            service.Apply(new FontSettings("Saved UI", string.Empty));

            Assert.Equal("Saved UI", ResourceFont(AvaloniaFontApplicationService.UiFontFamilyKey));
            Assert.Equal("Saved UI", ResourceFont(AvaloniaFontApplicationService.DefaultFontFamilyKey));
            Assert.Equal(BrowserFontCollection.MonospaceFamily, ResourceFont(AvaloniaFontApplicationService.ShortcutFontFamilyKey));
            Assert.Equal("fonts:chaptertool.browser", ResourceFamily(AvaloniaFontApplicationService.UiFontFamilyKey).Key?.ToString());
            Assert.Equal("fonts:chaptertool.browser", ResourceFamily(AvaloniaFontApplicationService.DefaultFontFamilyKey).Key?.ToString());
        }
        finally
        {
            foreach (var key in resourceKeys)
            {
                if (originalResources.TryGetValue(key, out var value))
                {
                    application.Resources[key] = value;
                }
                else
                {
                    application.Resources.Remove(key);
                }
            }
        }
    }

    [AvaloniaFact]
    public async Task Startup_defaults_exist_and_persisted_fonts_replace_them_asynchronously()
    {
        var application = Application.Current
            ?? throw new InvalidOperationException("Avalonia application was not initialized.");
        Assert.IsType<FontFamily>(FindResource(application, AvaloniaFontApplicationService.UiFontFamilyKey));
        Assert.IsType<FontFamily>(FindResource(application, AvaloniaFontApplicationService.MonospaceFontFamilyKey));

        var families = FontManager.Current.SystemFonts
            .Select(static family => family.Name)
            .Where(static name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToArray();
        Assert.NotEmpty(families);
        var ui = families[0];
        var mono = families.Length > 1 ? families[1] : families[0];
        var root = CreateTempDirectory();
        await new ChapterToolSettingsStore(root).SaveAsync(
            new ChapterToolSettings { Font = new FontSettings(ui, mono) },
            TestContext.Current.CancellationToken);

        using var composition = new AppCompositionRoot(settingsDirectory: root);
        await composition.AppearanceSettingsInitialization;

        Assert.Equal(ui, ResourceFont(AvaloniaFontApplicationService.UiFontFamilyKey));
        Assert.Equal(mono, ResourceFont(AvaloniaFontApplicationService.MonospaceFontFamilyKey));
    }

    [AvaloniaFact]
    public async Task Corrupt_font_settings_keep_defaults_and_main_window_usable()
    {
        var root = CreateTempDirectory();
        await File.WriteAllTextAsync(Path.Combine(root, ChapterToolSettingsStore.FileName), "{");

        using var composition = new AppCompositionRoot(settingsDirectory: root);
        var window = composition.CreateMainWindow();
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            await Task.Yield();

            Assert.NotNull(window.Content);
            Assert.Equal(FontFamily.Default.Name, ResourceFont(AvaloniaFontApplicationService.UiFontFamilyKey));
            Assert.Equal("monospace", ResourceFont(AvaloniaFontApplicationService.MonospaceFontFamilyKey));
            Assert.EndsWith(
                "monospace",
                AvaloniaFontApplicationService.DefaultMonospaceFontFamily,
                StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    private static string ResourceFont(string key)
    {
        var application = Application.Current!;
        return Assert.IsType<FontFamily>(FindResource(application, key)).Name;
    }

    private static FontFamily ResourceFamily(string key) =>
        Assert.IsType<FontFamily>(FindResource(Application.Current!, key));

    private static object? FindResource(Application application, string key) =>
        application.TryGetResource(key, application.ActualThemeVariant, out var resource)
            ? resource
            : null;

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class TestFontFamilyCatalog(params string[] familyNames) : IFontFamilyCatalog
    {
        private readonly IReadOnlyDictionary<string, string> families = familyNames
            .ToDictionary(static name => name, static name => name, StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<FontFamilyCatalogEntry> Families => families.Values
            .Select(static name => new FontFamilyCatalogEntry(name))
            .ToArray();

        public bool TryResolve(string? familyName, out string resolvedFamilyName)
        {
            if (familyName is not null && families.TryGetValue(familyName.Trim(), out resolvedFamilyName!))
            {
                return true;
            }

            resolvedFamilyName = string.Empty;
            return false;
        }
    }
}
