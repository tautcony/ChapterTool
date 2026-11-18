using System.Runtime.Versioning;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserFontPreferenceCoordinatorTests
{
    [Fact]
    public async Task FailedOptionalFontLoadKeepsAppearanceSelectionAndDraftUntilRetry()
    {
        var active = new FontSettings("Noto Sans", "Iosevka");
        var draft = new FontSettings("Noto Sans CJK JP", "Iosevka");
        var catalog = new TestFontFamilyCatalog(
        [
            "Noto Sans",
            "Iosevka",
            "Noto Sans CJK SC",
            "Noto Sans CJK JP",
        ]);
        var application = new RecordingFontApplicationService(catalog);
        var appearance = new SettingsAppearanceViewModel(
            new AppLocalizationManager("en-US"),
            fontFamilyCatalog: catalog,
            fontApplicationService: application);
        var optionalAttempts = 0;
        var coordinator = new BrowserFontLoadCoordinator(
            active,
            _ => ValueTask.CompletedTask,
            (_, _) =>
            {
                if (++optionalAttempts == 1)
                {
                    throw new IOException("optional face unavailable");
                }

                return ValueTask.CompletedTask;
            },
            settings =>
            {
                appearance.ApplyFontSettings(settings);
                application.Apply(settings);
            });

        Assert.True((await coordinator.EnsureRequiredFontsAsync()).Succeeded);
        Assert.Equal(active, appearance.CurrentFontSettings());
        Assert.Equal(active, application.ActiveSettings);

        var first = await coordinator.TryApplyDraftPreferencesAsync(draft);

        Assert.False(first.Succeeded);
        Assert.Equal(active, coordinator.ActivePreferences);
        Assert.Equal(draft, coordinator.DraftPreferences);
        Assert.Equal(active, appearance.CurrentFontSettings());
        Assert.Equal(active, application.ActiveSettings);

        var retry = await coordinator.RetryDraftPreferencesAsync();

        Assert.True(retry.Succeeded);
        Assert.Equal(draft, coordinator.ActivePreferences);
        Assert.Equal(draft, appearance.CurrentFontSettings());
        Assert.Equal(draft, application.ActiveSettings);
        Assert.Equal(new[] { active, draft }, application.AppliedSettings);
    }

    private sealed class RecordingFontApplicationService(IFontFamilyCatalog catalog) : IFontApplicationService
    {
        public FontSettings ActiveSettings { get; private set; } = FontSettings.Default;

        public List<FontSettings> AppliedSettings { get; } = [];

        public FontSettings Resolve(FontSettings settings) => FontSettingsResolver.Resolve(settings, catalog);

        public void Apply(FontSettings settings)
        {
            ActiveSettings = Resolve(settings);
            AppliedSettings.Add(ActiveSettings);
        }
    }

    private sealed class TestFontFamilyCatalog(string[] familyNames) : IFontFamilyCatalog
    {
        public IReadOnlyList<FontFamilyCatalogEntry> Families { get; } =
            familyNames.Select(static name => new FontFamilyCatalogEntry(name)).ToArray();

        public bool TryResolve(string? familyName, out string resolvedFamilyName)
        {
            var family = Families.FirstOrDefault(entry => string.Equals(
                entry.FamilyName,
                familyName,
                StringComparison.OrdinalIgnoreCase));
            resolvedFamilyName = family?.FamilyName ?? string.Empty;
            return family is not null;
        }
    }
}
