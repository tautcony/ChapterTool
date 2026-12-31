using System.Runtime.Versioning;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.PlatformPorts.SessionPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.ViewModels.Tools;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserHostEffectsContractTests
{
    [Fact]
    public async Task Browser_capabilities_hide_desktop_settings_and_localized_denial_is_shown_for_clipboard_copy()
    {
        var localizer = new AppLocalizationManager("en-US");
        var capabilities = ChapterTool.Wasm.Services.BrowserHostEffects.Capabilities;
        var preferences = new FakePreferenceSink(localizer);
        using var settings = new SettingsToolViewModel(
            preferences,
            settingsStore: null,
            localizer: localizer,
            fontFamilyCatalog: new UnavailableFontFamilyCatalog(),
            capabilities: capabilities,
            autoLoad: false);

        Assert.Equal(RuntimeSourceMode.BufferedPortable, capabilities.SourceMode);
        Assert.Equal(RuntimeOutputMode.BrowserDownload, capabilities.OutputMode);
        Assert.Equal(RuntimeSecondarySurfaceMode.InView, capabilities.SecondarySurfaceMode);
        Assert.True(capabilities.CanReadClipboard);
        Assert.True(capabilities.CanWriteClipboard);
        Assert.False(capabilities.CanConfigureExternalTools);
        Assert.False(capabilities.CanRunExternalProcesses);
        Assert.False(capabilities.CanOpenLocalPaths);
        Assert.True(settings.IsGeneralTabVisible);
        Assert.True(settings.IsUiLanguageVisible);
        Assert.False(settings.IsSaveDirectoryVisible);
        Assert.False(settings.IsExternalToolsVisible);
        Assert.False(settings.IsSettingsFolderVisible);

        var fontCatalog = new UnavailableFontFamilyCatalog();
        Assert.Empty(fontCatalog.Families);
        Assert.False(fontCatalog.TryResolve("System UI", out _));
        Assert.False((await new UnavailableExternalToolLocator().LocateAsync("ffprobe", CancellationToken.None)).Found);
        await new UnavailableShellService().OpenAsync("file:///local", CancellationToken.None);

        var logService = new ApplicationLogPanelProvider();
        logService.CreateLogger("Browser clipboard test").LogInformation("clipboard payload");
        using var logs = new LogToolViewModel(
            logService,
            localizer,
            new DeniedClipboardService(),
            capabilities: capabilities);
        logs.SelectedEntry = Assert.Single(logs.FilteredEntries);

        Assert.True(logs.HasClipboard);
        Assert.True(logs.CopySummaryCommand.CanExecute());
        await logs.CopySummaryCommand.ExecuteAsync();
        Assert.Equal(localizer.GetString("Status.Clipboard.WriteDenied"), logs.StatusText);

        foreach (var culture in new[] { "en-US", "zh-CN", "ja-JP" })
        {
            var localized = new AppLocalizationManager(culture);
            Assert.NotEqual("Status.Clipboard.WriteDenied", localized.GetString("Status.Clipboard.WriteDenied"));
        }
    }

    private sealed class FakePreferenceSink(AppLocalizationManager localizer) : IPreferenceSink
    {
        public IAppLocalizer Localizer => localizer;

        public string UiLanguage => localizer.CurrentCultureName;

        public int SaveFormatIndex => ChapterExportFormats.IndexOf(ChapterExportFormat.Txt);

        public string XmlLanguage => "eng";

        public OutputTextEncoding OutputTextEncoding => ChapterTool.Core.Exporting.OutputTextEncoding.Utf8;

        public decimal FrameAccuracyTolerance => 0.15m;

        public void ApplyLoadedSettings(AppSettings settings)
        {
        }

        public void ApplyLivePreferences(AppSettings settings)
        {
        }

        public ValueTask SaveUiLanguageAsync(string language, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    private sealed class DeniedClipboardService : IClipboardService
    {
        public ValueTask<string?> GetTextAsync(CancellationToken cancellationToken) =>
            ValueTask.FromException<string?>(new LocalizedHostEffectException("Status.Clipboard.ReadDenied"));

        public ValueTask SetTextAsync(string value, CancellationToken cancellationToken) =>
            ValueTask.FromException(new LocalizedHostEffectException("Status.Clipboard.WriteDenied"));
    }
}
