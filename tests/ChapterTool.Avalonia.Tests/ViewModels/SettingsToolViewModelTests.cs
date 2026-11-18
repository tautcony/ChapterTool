using ChapterTool.Avalonia.Services;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Transform;
using ChapterTool.Core.Transform.Expressions.Lua;
using ChapterTool.Infrastructure.Platform;
using ChapterTool.TestSupport;

namespace ChapterTool.Avalonia.Tests.ViewModels;

public sealed class SettingsToolViewModelTests
{
    [Fact]
    public async Task LoadsAndSavesDurablePreferences()
    {
        var appStore = new FakeSettingsStore(new AppSettings(
            SavingPath: "out",
            Language: "en-US",
            MkvToolnixPath: "mkv",
            FfprobePath: "ffprobe",
            DefaultSaveFormat: "Xml",
            DefaultXmlLanguage: "ja",
            OutputTextEncoding: "utf16le",
            EmitBom: true,
            FrameAccuracyTolerance: 0.02m));
        var themeStore = new FakeThemeSettingsState(ThemeSettings.Default);
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, themeStore, new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        viewModel.SelectedLanguage = "ja-JP";
        viewModel.SaveDirectory = "new-out";
        viewModel.MkvToolnixPath = null;
        viewModel.FfprobePath = "new-ffprobe";
        viewModel.DefaultSaveFormatIndex = viewModel.SaveFormatOptions.ToList().IndexOf("JSON");
        viewModel.DefaultXmlLanguageIndex = viewModel.XmlLanguageOptions.ToList().IndexOf("jpn");
        viewModel.OutputTextEncodingIndex = viewModel.OutputTextEncodingOptions.ToList().IndexOf("UTF-32 BE");
        viewModel.EmitBom = false;
        viewModel.FrameAccuracyTolerance = 0.2m;
        SelectPreset(viewModel, "solarized-dark");

        await viewModel.SaveCommand.ExecuteAsync();

        Assert.Equal("ja-JP", appStore.Current.Language);
        Assert.Equal(Path.GetFullPath("new-out"), appStore.Current.SavingPath);
        Assert.Null(appStore.Current.MkvToolnixPath);
        Assert.Equal(Path.GetFullPath("new-ffprobe"), appStore.Current.FfprobePath);
        Assert.Equal("Json", appStore.Current.DefaultSaveFormat);
        Assert.Equal("jpn", appStore.Current.DefaultXmlLanguage);
        Assert.Equal("utf32be", appStore.Current.OutputTextEncoding);
        Assert.False(appStore.Current.EmitBom);
        Assert.Equal(0.2m, appStore.Current.FrameAccuracyTolerance);

        // Default save format is a startup preference and must not rewrite the live session format.
        Assert.Equal(ChapterExportFormat.Txt, owner.SaveFormat);
        Assert.Equal("jpn", owner.XmlLanguage);
        Assert.Equal(OutputTextEncoding.Utf32BigEndian, owner.OutputTextEncoding);
        Assert.False(owner.EmitBom);
        Assert.Equal(0.2m, owner.FrameAccuracyTolerance);
        Assert.Equal(Path.GetFullPath("new-out"), owner.SaveDirectory);
        Assert.Equal("ja-JP", owner.UiLanguage);
        Assert.Equal("solarized-dark", themeStore.Current.PresetId);
        Assert.Equal(1, appStore.Loads);
        Assert.Equal(1, appStore.Saves);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task LoadFallsBackToDefaultsWhenSettingsStoreFails()
    {
        var owner = CreateOwner();
        var themeApplication = new FakeThemeApplicationService();
        var localizer = new AppLocalizationManager("en-US");
        var viewModel = CreateViewModel(
            owner,
            new ThrowingSettingsStore(),
            null,
            localizer,
            themeApplicationService: themeApplication);

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ChapterExportFormat.Txt, owner.SaveFormat);
        Assert.Equal(ThemePresetCatalog.DefaultPresetId, viewModel.Appearance.SelectedThemePreset.Id);
        Assert.Equal(ThemePresetCatalog.DefaultPresetId, themeApplication.LastApplied?.PresetId);
        Assert.True(viewModel.SettingsLoadFailed);
        Assert.Contains("defaults", viewModel.StatusText, StringComparison.OrdinalIgnoreCase);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task FailedSettingsSaveRetainsDraftAndLeavesChapterSaveAvailable()
    {
        var store = new FakeSettingsStore(new AppSettings()) { FailSave = true };
        var owner = CreateOwner();
        await owner.LoadCommand.ExecuteAsync("source.mkv");
        var viewModel = CreateViewModel(owner, store, null);
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);
        viewModel.SelectedLanguage = "ja-JP";

        await viewModel.SaveCommand.ExecuteAsync();

        Assert.True(viewModel.HasUnsavedChanges);
        Assert.Equal("ja-JP", viewModel.SelectedLanguage);
        Assert.NotEqual("Settings saved", viewModel.StatusText);
        Assert.True(viewModel.SaveCommand.CanExecute(null));
        Assert.True(owner.CanSave);
        Assert.True(owner.SaveCommand.CanExecute(null));
        await owner.SaveCommand.ExecuteAsync();
        Assert.True(owner.CanSave);
    }

    [Fact]
    public async Task LoadReportsUnexpectedApplyFailuresWithoutLeavingUnobservedTask()
    {
        var owner = CreateOwner();
        var observed = 0;

        var viewModel = new SettingsToolViewModel(
            owner.ToolSession.Preferences,
            new FakeSettingsStore(new AppSettings()),
            new AppLocalizationManager("en-US"),
            themeApplicationService: new ThrowingThemeApplicationService(),
            autoLoad: false,
            unexpectedErrorHandler: ErrorHandler);

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.True(viewModel.SettingsLoadFailed);
        Assert.Contains("unexpectedly", viewModel.StatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, observed);
        return;

        ValueTask ErrorHandler(Exception exception)
        {
            _ = exception;
            observed++;
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task RuntimeSafeSettingsApplyImmediatelyWithoutSavingStore()
    {
        var appStore = new FakeSettingsStore(new AppSettings(
            SavingPath: "saved",
            Language: "en-US",
            DefaultSaveFormat: "Txt",
            DefaultXmlLanguage: "und",
            EmitBom: true,
            FrameAccuracyTolerance: 0.10m));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        viewModel.SelectedLanguage = "ja-JP";
        viewModel.SaveDirectory = "live";
        viewModel.DefaultSaveFormatIndex = viewModel.SaveFormatOptions.ToList().IndexOf("JSON");
        viewModel.DefaultXmlLanguageIndex = viewModel.XmlLanguageOptions.ToList().IndexOf("jpn");
        viewModel.EmitBom = false;
        viewModel.FrameAccuracyTolerance = 0.20m;

        Assert.Equal("ja-JP", owner.UiLanguage);
        Assert.Equal(Path.GetFullPath("live"), owner.SaveDirectory);
        Assert.Equal(ChapterExportFormat.Txt, owner.SaveFormat);
        Assert.Equal("jpn", owner.XmlLanguage);
        Assert.False(owner.EmitBom);
        Assert.Equal(0.20m, owner.FrameAccuracyTolerance);
        Assert.Equal("saved", appStore.Current.SavingPath);
        Assert.Equal("en-US", appStore.Current.Language);
        Assert.True(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task SavePersistsLiveSettingsAndClearsUnsavedState()
    {
        var appStore = new FakeSettingsStore(new AppSettings(Language: "en-US", SavingPath: "saved"));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        viewModel.SelectedLanguage = "ja-JP";
        viewModel.SaveDirectory = "live";
        Assert.True(viewModel.HasUnsavedChanges);

        await viewModel.SaveCommand.ExecuteAsync();

        Assert.Equal("ja-JP", appStore.Current.Language);
        Assert.Equal(Path.GetFullPath("live"), appStore.Current.SavingPath);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task DiscardUnsavedChangesRestoresSavedRuntimeState()
    {
        var appStore = new FakeSettingsStore(new AppSettings(
            SavingPath: "saved",
            Language: "en-US",
            DefaultSaveFormat: "Txt",
            DefaultXmlLanguage: "und",
            FrameAccuracyTolerance: 0.10m));
        var themeStore = new FakeThemeSettingsState(new ThemeSettings("solarized-light"));
        var themeApplication = new FakeThemeApplicationService();
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(
            owner,
            appStore,
            themeStore,
            new AppLocalizationManager("en-US"),
            themeApplicationService: themeApplication);
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        viewModel.SelectedLanguage = "ja-JP";
        viewModel.SaveDirectory = "live";
        viewModel.DefaultSaveFormatIndex = viewModel.SaveFormatOptions.ToList().IndexOf("JSON");
        viewModel.FrameAccuracyTolerance = 0.20m;
        SelectPreset(viewModel, "ayu-dark");

        viewModel.DiscardUnsavedChanges();

        Assert.Equal("en-US", owner.UiLanguage);
        Assert.Equal(Path.GetFullPath("saved"), owner.SaveDirectory);
        Assert.Equal(ChapterExportFormat.Txt, owner.SaveFormat);
        Assert.Equal("und", owner.XmlLanguage);
        Assert.Equal(0.10m, owner.FrameAccuracyTolerance);
        Assert.Equal("solarized-light", themeApplication.LastApplied?.PresetId);
        Assert.Equal("en-US", appStore.Current.Language);
        Assert.Equal("solarized-light", themeStore.Current.PresetId);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task RepeatingFramePreferenceSavesReloadsDiscardsResetsAndSurvivesIntegerMode()
    {
        var appStore = new FakeSettingsStore(new AppSettings(
            FrameDisplayMode: "full-precision",
            ShowRepeatingFrameDecimals: false));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.False(viewModel.ShowRepeatingFrameDecimals);
        Assert.False(owner.ShowRepeatingFrameDecimals);
        Assert.True(viewModel.IsRepeatingFrameDecimalsEnabled);
        Assert.Equal(Core.Editing.FrameDisplayMode.FullPrecision, owner.EditingOptions.FrameDisplay);
        Assert.Equal(3, viewModel.FrameDisplayOptions.Count);

        viewModel.ShowRepeatingFrameDecimals = true;
        Assert.True(owner.ShowRepeatingFrameDecimals);
        viewModel.FrameDisplayModeIndex = 0;
        Assert.False(viewModel.IsRepeatingFrameDecimalsEnabled);
        Assert.True(viewModel.ShowRepeatingFrameDecimals);
        viewModel.FrameDisplayModeIndex = 1;
        Assert.False(viewModel.IsRepeatingFrameDecimalsEnabled);
        Assert.True(viewModel.ShowRepeatingFrameDecimals);
        viewModel.FrameDisplayModeIndex = 2;
        Assert.True(viewModel.IsRepeatingFrameDecimalsEnabled);

        viewModel.DiscardUnsavedChanges();
        Assert.False(viewModel.ShowRepeatingFrameDecimals);
        Assert.False(owner.ShowRepeatingFrameDecimals);

        viewModel.ShowRepeatingFrameDecimals = true;
        await viewModel.SaveCommand.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(appStore.Current.ShowRepeatingFrameDecimals);
        Assert.Equal("full-precision", appStore.Current.FrameDisplayMode);
        Assert.True(owner.ShowRepeatingFrameDecimals);

        var reloadStore = new FakeSettingsStore(appStore.Current);
        var reloadOwner = CreateOwner(reloadStore);
        var reloaded = CreateViewModel(reloadOwner, reloadStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await reloaded.LoadAsync(TestContext.Current.CancellationToken);
        Assert.True(reloaded.ShowRepeatingFrameDecimals);
        Assert.Equal(2, reloaded.FrameDisplayModeIndex);

        reloaded.ShowRepeatingFrameDecimals = false;
        await reloaded.ResetCommand.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(reloaded.ShowRepeatingFrameDecimals);
        Assert.True(reloadOwner.ShowRepeatingFrameDecimals);
        Assert.Equal(0, reloadStore.Saves);
    }

    [Fact]
    public async Task FrameAccuracyToleranceIsNormalizedBeforeSave()
    {
        var appStore = new FakeSettingsStore(new AppSettings(FrameAccuracyTolerance: -1m));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0.15m, viewModel.FrameAccuracyTolerance);

        viewModel.FrameAccuracyTolerance = 2m;
        await viewModel.SaveCommand.ExecuteAsync();

        Assert.Equal(0.30m, appStore.Current.FrameAccuracyTolerance);
        Assert.Equal(0.30m, owner.FrameAccuracyTolerance);
    }

    [Fact]
    public async Task FrameAccuracyToleranceSliderUsesContinuousBoundedValueAndDisplayText()
    {
        var appStore = new FakeSettingsStore(new AppSettings(FrameAccuracyTolerance: 0.10m));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        viewModel.FrameAccuracyToleranceSliderValue = 0.173;

        Assert.Equal(0.173m, viewModel.FrameAccuracyTolerance);
        Assert.Equal("0.173", viewModel.FrameAccuracyToleranceDisplayText);

        viewModel.FrameAccuracyToleranceSliderValue = 0.001;

        Assert.Equal(0.01m, viewModel.FrameAccuracyTolerance);
        Assert.Equal("0.01", viewModel.FrameAccuracyToleranceDisplayText);
    }

    [Fact]
    public async Task FrameAccuracyToleranceSliderSnapsNearRecommendedValues()
    {
        var appStore = new FakeSettingsStore(new AppSettings(FrameAccuracyTolerance: 0.15m));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        viewModel.FrameAccuracyToleranceSliderValue = 0.141;

        Assert.Equal(0.15m, viewModel.FrameAccuracyTolerance);
        Assert.Equal("0.15", viewModel.FrameAccuracyToleranceDisplayText);

        viewModel.FrameAccuracyToleranceSliderValue = 0.173;

        Assert.Equal(0.173m, viewModel.FrameAccuracyTolerance);
        Assert.Equal("0.173", viewModel.FrameAccuracyToleranceDisplayText);
    }

    [Fact]
    public async Task FrameAccuracyToleranceSliderDoesNotRewriteThumbValueWhenSnapping()
    {
        var appStore = new FakeSettingsStore(new AppSettings(FrameAccuracyTolerance: 0.10m));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);
        var sliderNotifications = 0;
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SettingsToolViewModel.FrameAccuracyToleranceSliderValue))
            {
                sliderNotifications++;
            }
        };

        viewModel.FrameAccuracyToleranceSliderValue = 0.141;

        Assert.Equal(0.141, viewModel.FrameAccuracyToleranceSliderValue, precision: 3);
        Assert.Equal(0.15m, viewModel.FrameAccuracyTolerance);
        Assert.Equal("0.15", viewModel.FrameAccuracyToleranceDisplayText);
        Assert.Equal(1, sliderNotifications);
    }

    [Fact]
    public void SaveFormatOptionsExposeSingleQpfileEntry()
    {
        var viewModel = CreateViewModel(
            CreateOwner(),
            null,
            null,
            new AppLocalizationManager("en-US"));

        Assert.Contains("TXT", viewModel.SaveFormatOptions);
        Assert.Contains("XML", viewModel.SaveFormatOptions);
        Assert.Contains("QPFile", viewModel.SaveFormatOptions);
        Assert.Contains("TsmuxerMeta", viewModel.SaveFormatOptions);
        Assert.Contains("CUE", viewModel.SaveFormatOptions);
        Assert.Contains("JSON", viewModel.SaveFormatOptions);
        Assert.DoesNotContain("Qpf", viewModel.SaveFormatOptions);
        Assert.DoesNotContain("Chapter2Qpfile", viewModel.SaveFormatOptions);
        Assert.Equal(9, viewModel.SaveFormatOptions.Count);
    }

    [Fact]
    public void XmlLanguageDisplayOptionsMatchMainWindowFormat()
    {
        var viewModel = CreateViewModel(
            CreateOwner(),
            null,
            null,
            new AppLocalizationManager("en-US"));

        var index = viewModel.XmlLanguageOptions.ToList().IndexOf("jpn");
        var entry = viewModel.XmlLanguageDisplayOptions[index];

        Assert.Equal("jpn", entry.MainText);
        Assert.Equal("Japanese", entry.RemarkText);
        Assert.Equal("jpn（Japanese）", entry.DisplayText);
    }

    [Fact]
    public void XmlLanguageDisplayOptionsRefreshAfterUiLanguageSwitch()
    {
        var localizer = new AppLocalizationManager("en-US");
        var owner = CreateOwner(localizer: localizer);
        var viewModel = CreateViewModel(owner, null, null, localizer);
        var notifications = new List<string?>();
        viewModel.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

        localizer.SetCulture("zh-CN");
        var entry = viewModel.XmlLanguageDisplayOptions[viewModel.XmlLanguageOptions.ToList().IndexOf("und")];

        Assert.Contains(nameof(SettingsToolViewModel.XmlLanguageDisplayOptions), notifications);
        Assert.Equal("未确定", entry.RemarkText);
        Assert.Equal("und（未确定）", entry.DisplayText);
    }

    [Fact]
    public void DisposedViewModelStopsRefreshingLocalizedOptions()
    {
        var localizer = new AppLocalizationManager("en-US");
        var owner = CreateOwner(localizer: localizer);
        var viewModel = CreateViewModel(owner, null, null, localizer);
        var notifications = 0;
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SettingsToolViewModel.XmlLanguageDisplayOptions))
            {
                notifications++;
            }
        };

        viewModel.Dispose();
        localizer.SetCulture("zh-CN");

        Assert.Equal(0, notifications);
    }

    [Fact]
    public async Task AppearanceChangesApplyThemeImmediately()
    {
        var appStore = new FakeSettingsStore(new AppSettings(Language: "en-US"));
        var themeStore = new FakeThemeSettingsState(ThemeSettings.Default);
        var themeApplication = new FakeThemeApplicationService();
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(
            owner,
            appStore,
            themeStore,
            new AppLocalizationManager("en-US"),
            themeApplicationService: themeApplication);
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        SelectPreset(viewModel, "gruvbox-dark");

        Assert.Equal("gruvbox-dark", themeApplication.LastApplied?.PresetId);
        Assert.Equal(ThemeSettings.Default, themeStore.Current);
        Assert.True(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task DiscardUnsavedAppearanceChangesRestoresLoadedTheme()
    {
        var appStore = new FakeSettingsStore(new AppSettings(Language: "en-US"));
        var themeStore = new FakeThemeSettingsState(new ThemeSettings("solarized-light"));
        var themeApplication = new FakeThemeApplicationService();
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(
            owner,
            appStore,
            themeStore,
            new AppLocalizationManager("en-US"),
            themeApplicationService: themeApplication);
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        SelectPreset(viewModel, "ayu-dark");
        viewModel.DiscardUnsavedAppearanceChanges();

        Assert.Equal("solarized-light", viewModel.Appearance.SelectedThemePreset.Id);
        Assert.Equal("solarized-light", themeApplication.LastApplied?.PresetId);
        Assert.Equal("solarized-light", themeStore.Current.PresetId);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task DiscardAfterSaveKeepsSavedAppearanceChanges()
    {
        var appStore = new FakeSettingsStore(new AppSettings());
        var themeStore = new FakeThemeSettingsState(new ThemeSettings("solarized-light"));
        var themeApplication = new FakeThemeApplicationService();
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(
            owner,
            appStore,
            themeStore,
            new AppLocalizationManager("en-US"),
            themeApplicationService: themeApplication);
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        SelectPreset(viewModel, "ayu-dark");
        await viewModel.SaveCommand.ExecuteAsync();
        viewModel.DiscardUnsavedAppearanceChanges();

        Assert.Equal("ayu-dark", viewModel.Appearance.SelectedThemePreset.Id);
        Assert.Equal("ayu-dark", themeApplication.LastApplied?.PresetId);
        Assert.Equal("ayu-dark", themeStore.Current.PresetId);
    }

    [Fact]
    public async Task ResetSelectsDefaultPresetWithoutPersistingIt()
    {
        var appStore = new FakeSettingsStore(new AppSettings());
        var themeStore = new FakeThemeSettingsState(new ThemeSettings("ayu-dark"));
        var themeApplication = new FakeThemeApplicationService();
        var viewModel = CreateViewModel(
            CreateOwner(appStore),
            appStore,
            themeStore,
            new AppLocalizationManager("en-US"),
            themeApplicationService: themeApplication);
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        await viewModel.ResetCommand.ExecuteAsync();

        Assert.Equal(ThemePresetCatalog.DefaultPresetId, viewModel.Appearance.SelectedThemePreset.Id);
        Assert.Equal(ThemePresetCatalog.DefaultPresetId, themeApplication.LastApplied?.PresetId);
        Assert.Equal("ayu-dark", themeStore.Current.PresetId);
        Assert.True(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task PresetDisplayNamesRefreshWithoutChangingStableSelection()
    {
        var localizer = new AppLocalizationManager("en-US");
        var appStore = new FakeSettingsStore(new AppSettings(Language: "en-US"));
        var viewModel = CreateViewModel(
            CreateOwner(appStore, localizer),
            appStore,
            new FakeThemeSettingsState(ThemeSettings.Default),
            localizer);
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);
        SelectPreset(viewModel, "ayu-mirage");

        Assert.Equal("Ayu Mirage", viewModel.Appearance.SelectedThemePreset.DisplayName);
        localizer.SetCulture("zh-CN");
        Assert.Equal("ayu-mirage", viewModel.Appearance.SelectedThemePreset.Id);
        Assert.Equal("Ayu 幻景", viewModel.Appearance.SelectedThemePreset.DisplayName);
        Assert.Contains("Ayu 幻景", viewModel.Appearance.ThemePreviewAutomationName, StringComparison.Ordinal);

        localizer.SetCulture("ja-JP");
        Assert.Equal("ayu-mirage", viewModel.Appearance.SelectedThemePreset.Id);
        Assert.Equal("Ayu ミラージュ", viewModel.Appearance.SelectedThemePreset.DisplayName);
    }

    [Fact]
    public async Task ClearPathRestoresDiscoveryStatus()
    {
        var appStore = new FakeSettingsStore(new AppSettings(FfprobePath: "missing"));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        await viewModel.ClearFfprobeCommand.ExecuteAsync();

        Assert.Null(viewModel.FfprobePath);
        Assert.Contains("PATH", viewModel.FfprobeStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolValidationUsesDirectoryExecutableExpansion()
    {
        var root = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var executableName = OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe";
        var executable = Path.Combine(root, executableName);
        await File.WriteAllTextAsync(executable, string.Empty);
        var appStore = new FakeSettingsStore(new AppSettings(FfprobePath: root));
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"));

        try
        {
            await viewModel.LoadAsync(TestContext.Current.CancellationToken);

            Assert.Contains(executable, viewModel.FfprobeStatus, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ValidateToolsDiscoversAndFillsExternalToolPaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var mkvextract = Path.Combine(root, ToolExecutable("mkvextract"));
        var ffprobe = Path.Combine(root, ToolExecutable("ffprobe"));
        await File.WriteAllTextAsync(mkvextract, string.Empty);
        await File.WriteAllTextAsync(ffprobe, string.Empty);
        var appStore = new FakeSettingsStore(new AppSettings());
        var owner = CreateOwner(appStore);
        var locator = new FakeExternalToolLocator(new Dictionary<string, ExternalToolLocation>(StringComparer.OrdinalIgnoreCase)
        {
            ["mkvextract"] = new(true, mkvextract),
            ["ffprobe"] = new(true, ffprobe)
        });
        var viewModel = CreateViewModel(
            owner,
            appStore,
            new FakeThemeSettingsState(ThemeSettings.Default),
            new AppLocalizationManager("en-US"),
            externalToolLocator: locator);

        try
        {
            await viewModel.LoadAsync(TestContext.Current.CancellationToken);
            await viewModel.ValidateToolsCommand.ExecuteAsync();

            Assert.Equal(mkvextract, viewModel.MkvToolnixPath);
            Assert.Equal(ffprobe, viewModel.FfprobePath);
            Assert.Contains(mkvextract, viewModel.MkvToolnixStatus, StringComparison.Ordinal);
            Assert.Contains(ffprobe, viewModel.FfprobeStatus, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PickerCommandsUseInjectedPicker()
    {
        var appStore = new FakeSettingsStore(new AppSettings());
        var picker = new FakeSettingsPicker("picked-directory", "picked-executable");
        var owner = CreateOwner(appStore);
        var viewModel = CreateViewModel(owner, appStore, new FakeThemeSettingsState(ThemeSettings.Default), new AppLocalizationManager("en-US"), picker);

        await viewModel.BrowseSaveDirectoryCommand.ExecuteAsync();
        await viewModel.BrowseFfprobeCommand.ExecuteAsync();

        Assert.Equal(Path.GetFullPath("picked-directory"), viewModel.SaveDirectory);
        Assert.Equal(Path.GetFullPath("picked-executable"), viewModel.FfprobePath);
    }

    [Fact]
    public async Task Font_selections_apply_independently_save_reset_and_discard()
    {
        var appStore = new FakeSettingsStore(new AppSettings(Language: "en-US"));
        var fontStore = new FakeFontSettingsState(new FontSettings("UI One", "Mono One"));
        var catalog = new AvaloniaFontFamilyCatalog(["UI One", "UI Two", "Mono One", "Mono Two"]);
        var application = new FakeFontApplicationService(catalog);
        var viewModel = CreateViewModel(
            CreateOwner(appStore),
            appStore,
            new FakeThemeSettingsState(ThemeSettings.Default),
            new AppLocalizationManager("en-US"),
            fontState: fontStore,
            fontFamilyCatalog: catalog,
            fontApplicationService: application);
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        SelectUiFont(viewModel, "UI Two");
        Assert.Equal(new FontSettings("UI Two", "Mono One"), application.LastApplied);
        Assert.Equal(new FontSettings("UI One", "Mono One"), fontStore.Current);
        Assert.True(viewModel.HasUnsavedChanges);

        SelectMonospaceFont(viewModel, "Mono Two");
        await viewModel.SaveCommand.ExecuteAsync();
        Assert.Equal(new FontSettings("UI Two", "Mono Two"), fontStore.Current);
        Assert.False(viewModel.HasUnsavedChanges);

        viewModel.Appearance.SelectedUiFontFamilyIndex = 0;
        viewModel.Appearance.SelectedMonospaceFontFamilyIndex = 0;
        viewModel.DiscardUnsavedAppearanceChanges();
        Assert.Equal("UI Two", viewModel.Appearance.SelectedUiFontFamily.FamilyName);
        Assert.Equal("Mono Two", viewModel.Appearance.SelectedMonospaceFontFamily.FamilyName);
        Assert.False(viewModel.HasUnsavedChanges);

        await viewModel.ResetCommand.ExecuteAsync();
        Assert.True(viewModel.Appearance.SelectedUiFontFamily.IsDefault);
        Assert.True(viewModel.Appearance.SelectedMonospaceFontFamily.IsDefault);
        Assert.Equal(new FontSettings("UI Two", "Mono Two"), fontStore.Current);
        Assert.True(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task Unavailable_saved_fonts_fall_back_without_write_or_dirty_state()
    {
        var fontStore = new FakeFontSettingsState(new FontSettings("Missing UI", "Mono One"));
        var catalog = new AvaloniaFontFamilyCatalog(["UI One", "Mono One"]);
        var application = new FakeFontApplicationService(catalog);
        var viewModel = CreateViewModel(
            CreateOwner(),
            null,
            null,
            new AppLocalizationManager("en-US"),
            fontState: fontStore,
            fontFamilyCatalog: catalog,
            fontApplicationService: application);

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.True(viewModel.Appearance.SelectedUiFontFamily.IsDefault);
        Assert.Equal("Mono One", viewModel.Appearance.SelectedMonospaceFontFamily.FamilyName);
        Assert.Equal(new FontSettings("Missing UI", "Mono One"), fontStore.Current);
        Assert.Equal(0, fontStore.Saves);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public Task Font_default_labels_refresh_without_changing_canonical_selections()
    {
        try
        {
            var localizer = new AppLocalizationManager("en-US");
            var catalog = new AvaloniaFontFamilyCatalog(["UI One", "Mono One"]);
            var viewModel = CreateViewModel(
                CreateOwner(localizer: localizer),
                null,
                null,
                localizer,
                fontFamilyCatalog: catalog,
                fontApplicationService: new FakeFontApplicationService(catalog));

            SelectUiFont(viewModel, "UI One");
            SelectMonospaceFont(viewModel, "Mono One");
            Assert.Equal("System default", viewModel.Appearance.UiFontFamilies[0].DisplayName);

            localizer.SetCulture("zh-CN");

            Assert.Equal("UI One", viewModel.Appearance.SelectedUiFontFamily.FamilyName);
            Assert.Equal("Mono One", viewModel.Appearance.SelectedMonospaceFontFamily.FamilyName);
            Assert.Equal("系统默认", viewModel.Appearance.UiFontFamilies[0].DisplayName);
            Assert.Contains("界面字体预览", viewModel.Appearance.UiFontPreviewAutomationName, StringComparison.Ordinal);
            Assert.Contains("章节字幕", viewModel.Appearance.FontPreviewText, StringComparison.Ordinal);
            return Task.CompletedTask;
        }
        catch (Exception exception)
        {
            return Task.FromException(exception);
        }
    }

    [Fact]
    public Task Localized_font_family_names_follow_language_without_changing_canonical_identity()
    {
        try
        {
            var localizer = new AppLocalizationManager("en-US");
            var catalog = AvaloniaFontFamilyCatalog.FromEntries(
            [
                new FontFamilyCatalogEntry(
                    "Canonical Family",
                    new Dictionary<string, string>
                    {
                        ["zh-CN"] = "简体字体名",
                        ["ja-JP"] = "日本語フォント名"
                    })
            ]);
            var viewModel = CreateViewModel(
                CreateOwner(localizer: localizer),
                null,
                null,
                localizer,
                fontFamilyCatalog: catalog,
                fontApplicationService: new FakeFontApplicationService(catalog));
            SelectUiFont(viewModel, "Canonical Family");

            Assert.Equal("Canonical Family", viewModel.Appearance.SelectedUiFontFamily.DisplayName);
            localizer.SetCulture("zh-CN");
            Assert.Equal("Canonical Family", viewModel.Appearance.SelectedUiFontFamily.FamilyName);
            Assert.Equal("简体字体名", viewModel.Appearance.SelectedUiFontFamily.DisplayName);

            localizer.SetCulture("ja-JP");
            Assert.Equal("Canonical Family", viewModel.Appearance.SelectedUiFontFamily.FamilyName);
            Assert.Equal("日本語フォント名", viewModel.Appearance.SelectedUiFontFamily.DisplayName);
            return Task.CompletedTask;
        }
        catch (Exception exception)
        {
            return Task.FromException(exception);
        }
    }

    private static void SelectPreset(SettingsToolViewModel viewModel, string presetId)
    {
        var index = viewModel.Appearance.ThemePresets.ToList().FindIndex(option => option.Id == presetId);
        Assert.True(index >= 0, $"Preset not found: {presetId}");
        viewModel.Appearance.SelectedThemePresetIndex = index;
    }

    private static void SelectUiFont(SettingsToolViewModel viewModel, string familyName)
    {
        var index = viewModel.Appearance.UiFontFamilies.ToList().FindIndex(option => option.FamilyName == familyName);
        Assert.True(index >= 0, $"UI font not found: {familyName}");
        viewModel.Appearance.SelectedUiFontFamilyIndex = index;
    }

    private static void SelectMonospaceFont(SettingsToolViewModel viewModel, string familyName)
    {
        var index = viewModel.Appearance.MonospaceFontFamilies.ToList().FindIndex(option => option.FamilyName == familyName);
        Assert.True(index >= 0, $"Monospace font not found: {familyName}");
        viewModel.Appearance.SelectedMonospaceFontFamilyIndex = index;
    }

    private static SettingsToolViewModel CreateViewModel(
        MainWindowViewModel owner,
        ISettingsStore<ChapterToolSettings>? settingsStore,
        FakeThemeSettingsState? themeState,
        IAppLocalizer? localizer = null,
        ISettingsPickerService? picker = null,
        IExternalToolLocator? externalToolLocator = null,
        IThemeApplicationService? themeApplicationService = null,
        FakeFontSettingsState? fontState = null,
        IFontFamilyCatalog? fontFamilyCatalog = null,
        IFontApplicationService? fontApplicationService = null)
    {
        if (settingsStore is null && (themeState is not null || fontState is not null))
        {
            settingsStore = new FakeSettingsStore(new AppSettings());
        }

        if (settingsStore is FakeSettingsStore fakeStore)
        {
            fakeStore.Configure(themeState, fontState);
        }

        return new SettingsToolViewModel(
            owner.ToolSession.Preferences,
            settingsStore,
            localizer,
            picker,
            externalToolLocator,
            themeApplicationService,
            fontFamilyCatalog: fontFamilyCatalog,
            fontApplicationService: fontApplicationService,
            autoLoad: false);
    }

    private static MainWindowViewModel CreateOwner(
        ISettingsStore<ChapterToolSettings>? settingsStore = null,
        IAppLocalizer? localizer = null)
    {
        var logService = new ApplicationLogPanelProvider();
        var formatter = new ChapterTimeFormatter();
        var expressionEngine = new LuaExpressionScriptService();

        return new MainWindowViewModel(
            new DesktopChapterSourceLoader(new FakeLoadService()),
            new FakeSaveService(),
            new ChapterEditingService(formatter),
            new ChapterSegmentService(),
            new FakeWindowService(),
            formatter,
            logService,
            TestApplicationLogger.Create<MainWindowViewModel>(logService),
            new FrameRateService(),
            localizer ?? new AppLocalizationManager("en-US"),
            expressionEngine,
            new ChapterExportService(formatter),
            settingsStore: settingsStore);
    }

    private sealed class FakeSettingsStore(AppSettings initial) : ISettingsStore<ChapterToolSettings>
    {
        private FakeThemeSettingsState? themeStore;
        private FakeFontSettingsState? fontStore;

        public ChapterToolSettings CurrentSettings { get; private set; } = new() { Application = initial };

        public AppSettings Current => CurrentSettings.Application;

        public int Loads { get; private set; }

        public int Saves { get; private set; }

        public bool FailSave { get; set; }

        public void Configure(FakeThemeSettingsState? themeState, FakeFontSettingsState? fontState)
        {
            themeStore = themeState;
            fontStore = fontState;
            CurrentSettings = CurrentSettings with
            {
                Theme = themeState?.Current ?? CurrentSettings.Theme,
                Font = fontState?.Current ?? CurrentSettings.Font,
            };
        }

        public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken)
        {
            Loads++;
            return ValueTask.FromResult(CurrentSettings);
        }

        public ValueTask SaveAsync(ChapterToolSettings settings, CancellationToken cancellationToken)
        {
            Saves++;
            if (FailSave)
            {
                return ValueTask.FromException(new IOException("settings storage denied"));
            }

            CurrentSettings = settings;
            themeStore?.SetCurrent(settings.Theme);
            fontStore?.SetCurrent(settings.Font, saved: true);
            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(
            Func<ChapterToolSettings, ChapterToolSettings> update,
            CancellationToken cancellationToken)
        {
            CurrentSettings = update(CurrentSettings);
            themeStore?.SetCurrent(CurrentSettings.Theme);
            fontStore?.SetCurrent(CurrentSettings.Font, saved: true);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeThemeSettingsState(ThemeSettings initial)
    {
        public ThemeSettings Current { get; private set; } = initial;

        public void SetCurrent(ThemeSettings settings) => Current = settings;
    }

    private sealed class FakeFontSettingsState(FontSettings initial)
    {
        public FontSettings Current { get; private set; } = initial;

        public int Saves { get; private set; }

        public void SetCurrent(FontSettings settings, bool saved)
        {
            Current = settings;
            if (saved)
            {
                Saves++;
            }
        }
    }

    private sealed class ThrowingSettingsStore : ISettingsStore<ChapterToolSettings>
    {
        public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken) =>
            ValueTask.FromException<ChapterToolSettings>(new CorruptSettingsFileException("settings.json", "settings.json.bad", new InvalidDataException()));

        public ValueTask SaveAsync(ChapterToolSettings settings, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask UpdateAsync(
            Func<ChapterToolSettings, ChapterToolSettings> update,
            CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    private sealed class FakeThemeApplicationService : IThemeApplicationService
    {
        public ThemeSettings? LastApplied { get; private set; }

        public void Apply(ThemeSettings settings) => LastApplied = settings;
    }

    private sealed class ThrowingThemeApplicationService : IThemeApplicationService
    {
        public void Apply(ThemeSettings settings) => throw new InvalidOperationException("theme apply failed");
    }

    private sealed class FakeFontApplicationService(IFontFamilyCatalog catalog) : IFontApplicationService
    {
        public FontSettings? LastApplied { get; private set; }

        public FontSettings Resolve(FontSettings settings) => FontSettingsResolver.Resolve(settings, catalog);

        public void Apply(FontSettings settings) => LastApplied = Resolve(settings);
    }

    private sealed class FakeSettingsPicker(string directory, string executable) : ISettingsPickerService
    {
        public ValueTask<string?> PickDirectoryAsync(string title, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(directory);

        public ValueTask<string?> PickExecutableAsync(string title, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(executable);
    }

    private sealed class FakeExternalToolLocator(IReadOnlyDictionary<string, ExternalToolLocation> locations) : IExternalToolLocator
    {
        public ValueTask<ExternalToolLocation> LocateAsync(string toolId, CancellationToken cancellationToken) =>
            ValueTask.FromResult(
                locations.TryGetValue(toolId, out var location)
                    ? location
                    : new ExternalToolLocation(false, null, ChapterDiagnosticCode.MissingDependency, toolId));
    }

    private sealed class FakeLoadService : IChapterLoadService
    {
        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new ChapterImportResult(
                true,
                [new ChapterImportSource(path, [new ChapterImportEntry("default", "default", new ChapterSet(path, path, ChapterImportFormat.Ogm, FrameRateValue.Approximate(24m), TimeSpan.Zero, []))])],
                []));
    }

    private static string ToolExecutable(string name) => OperatingSystem.IsWindows() ? $"{name}.exe" : name;

    private sealed class FakeSaveService : IChapterSaveService
    {
        public ValueTask<ChapterExportResult> SaveAsync(ChapterSet info, ChapterSerializationOptions options, string? directory, CancellationToken cancellationToken, string? sourcePath = null) =>
            ValueTask.FromResult(new ChapterExportResult(true, "ok", ".txt", []));
    }

    private sealed class FakeWindowService : IAuxiliaryToolHost
    {
        public ValueTask<AuxiliaryToolResult> OpenAsync(ToolId toolId, AuxiliaryToolRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuxiliaryToolResult(AuxiliaryToolResultKind.Opened, toolId));

        public ValueTask<AuxiliaryToolResult> CloseAsync(ToolId toolId, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuxiliaryToolResult(AuxiliaryToolResultKind.Closed, toolId));

        public void Dispose()
        {
        }
    }
}
