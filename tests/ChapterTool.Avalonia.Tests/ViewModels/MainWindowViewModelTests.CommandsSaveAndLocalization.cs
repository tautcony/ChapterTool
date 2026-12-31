using System.ComponentModel;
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
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;
using ChapterTool.Core.Transform.Expressions.Lua;
using ChapterTool.Infrastructure.Platform;
using ChapterTool.TestSupport;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.Tests.ViewModels;

public sealed partial class MainWindowViewModelTests
{
    [Fact]
    public async Task ShortcutsRouteToCommandsAndClipSelection()
    {
        var load = new FakeLoadService(ImportResult("movie.mpls", Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A")), Info(ChapterImportFormat.Mpls, "00002", new Chapter(1, TimeSpan.FromSeconds(1), "B"))));
        var save = new FakeSaveService();
        var vm = CreateViewModel(load, save);
        await vm.LoadCommand.ExecuteAsync("movie.mpls");
        var router = new ShortcutRouter(vm);

        await router.RouteAsync("Ctrl+S");

        Assert.Equal(0, vm.SelectedClipIndex);
        Assert.NotNull(save.LastOptions);
    }

    [Fact]
    public async Task MacOpenAndSaveAliasesRouteThroughTheActiveShortcutMapping()
    {
        var load = new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.Zero, "A"))));
        var save = new FakeSaveService();
        var vm = CreateViewModel(load, save);
        var loadedPath = string.Empty;
        var router = new ShortcutRouter(vm, load: () =>
        {
            loadedPath = "opened.txt";
            return ValueTask.CompletedTask;
        });

        await router.RouteAsync("Meta+O");
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await router.RouteAsync("Meta+S");

        Assert.Equal("opened.txt", loadedPath);
        Assert.NotNull(save.LastOptions);
    }

    [Fact]
    public async Task GridCommandsEditDeleteInsertAndRefreshRows()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Renamed"));
        await vm.InsertCommand.ExecuteAsync(1);
        await vm.DeleteCommand.ExecuteAsync(new HashSet<int> { 1 });

        Assert.Equal("Renamed", vm.Rows[0].Name);
        Assert.Single(vm.Rows);
    }

    [Fact]
    public async Task AuxiliaryWindowCommandsUseWindowService()
    {
        var windows = new FakeWindowService();
        var vm = CreateViewModel(windowService: windows);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.PreviewCommand.ExecuteAsync();
        await vm.LogCommand.ExecuteAsync();

        Assert.Equal(["preview", "log"], windows.Opened);
    }

    [Fact]
    public async Task PreviewAndStructuredLogUseCurrentChapterState()
    {
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(logService: log);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Txt;

        Assert.Contains("CHAPTER01=", vm.BuildPreview(), StringComparison.Ordinal);
        Assert.Contains(log.Entries, entry =>
            entry is { Level: LogLevel.Information } &&
            entry.Message.StartsWith("Loading source: path='", StringComparison.Ordinal) &&
            string.Equals(entry.Category, typeof(MainWindowViewModel).FullName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task PreviewCommandRequiresLoadedChapterState()
    {
        var windows = new FakeWindowService();
        var vm = CreateViewModel(windowService: windows);

        Assert.False(vm.PreviewCommand.CanExecute());
        await vm.PreviewCommand.ExecuteAsync();
        Assert.Empty(windows.Opened);

        await vm.LoadCommand.ExecuteAsync("movie.txt");

        Assert.True(vm.PreviewCommand.CanExecute());
        await vm.PreviewCommand.ExecuteAsync();
        Assert.Equal(["preview"], windows.Opened);
    }

    [Fact]
    public async Task OpenRelatedMediaUsesShellServiceWhenReferenceExists()
    {
        var root = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var media = Path.Combine(root, "movie.m2ts");
        await File.WriteAllBytesAsync(media, [0]);
        var shell = new FakeShellService();
        var info = Info(ChapterImportFormat.Mpls, "movie.m2ts", new Chapter(1, TimeSpan.Zero, "A"));
        var entry = new ChapterImportEntry("clip-0", "movie.m2ts", info, ReferencedMediaFiles: [new ReferencedMediaFile("movie.m2ts", "movie.m2ts")]);
        var load = new FakeLoadService(new ChapterImportResult(true, [new ChapterImportSource(Path.Combine(root, "movie.mpls"), [entry])], []));
        var vm = CreateViewModel(load, shellService: shell);

        try
        {
            await vm.LoadCommand.ExecuteAsync(Path.Combine(root, "movie.mpls"));
            await vm.OpenRelatedMediaCommand.ExecuteAsync();

            Assert.Equal(media, shell.Opened.Single());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ZonesAndForwardShiftUseEditingServices()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.InsertCommand.ExecuteAsync(1);
        await vm.EditTimeCommand.ExecuteAsync(new ChapterCellEdit(1, "00:00:10.000"));
        vm.UpdateSelectedRows(new HashSet<int> { 0 });

        var zones = vm.CreateZonesText();
        await vm.ToolSession.ChapterEdit.ShiftFramesForwardAsync(24);

        Assert.StartsWith("--zones ", zones, StringComparison.Ordinal);
        Assert.Equal(2, vm.Rows.Count);
        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        Assert.Equal("00:00:10.000", vm.Rows[1].TimeText);
        Assert.Contains("negative", vm.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SaveCommandUsesConfiguredSaveDirectoryWhenSet()
    {
        var configured = Path.GetFullPath("configured-out");
        var store = new FakeSettingsStore(new AppSettings(SavingPath: configured, Language: "en-US"));
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save, settingsStore: store);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.SaveCommand.ExecuteAsync();

        Assert.Equal(configured, save.LastDirectory);
        Assert.Equal(configured, vm.SaveDirectory);
        Assert.Equal(configured, store.Current.Application.SavingPath);
    }

    [Fact]
    public async Task SaveCommandFallsBackToSourceDirectoryWhenSaveDirectoryUnset()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        var sourcePath = Path.GetFullPath(Path.Combine("source-dir", "movie.txt"));

        await vm.LoadCommand.ExecuteAsync(sourcePath);
        await vm.SaveCommand.ExecuteAsync();

        Assert.Equal(Path.GetDirectoryName(sourcePath), save.LastDirectory);
        Assert.Null(vm.SaveDirectory);
    }

    [Fact]
    public async Task BrowserDownloadModeDoesNotResolveConfiguredOrSourceDirectories()
    {
        var configured = Path.GetFullPath("configured-out");
        var sourcePath = Path.GetFullPath(Path.Combine("source-dir", "movie.txt"));
        var save = new FakeSaveService();
        var capabilities = new RuntimeCapabilities(
            RuntimeSourceMode.LocalPath,
            RuntimeOutputMode.BrowserDownload,
            RuntimeSecondarySurfaceMode.InView,
            CanReadClipboard: false,
            CanWriteClipboard: false,
            CanConfigureExternalTools: false,
            CanRunExternalProcesses: false,
            CanOpenLocalPaths: false);
        var vm = CreateViewModel(saveService: save, capabilities: capabilities);
        vm.SaveDirectory = configured;

        await vm.LoadCommand.ExecuteAsync(sourcePath);
        await vm.SaveCommand.ExecuteAsync();

        Assert.Empty(vm.EffectiveSaveDirectoryDisplay);
        Assert.Null(save.LastDirectory);
        Assert.Equal(configured, vm.SaveDirectory);

        var sourceOnlySave = new FakeSaveService();
        var sourceOnlyVm = CreateViewModel(saveService: sourceOnlySave, capabilities: capabilities);
        await sourceOnlyVm.LoadCommand.ExecuteAsync(sourcePath);
        await sourceOnlyVm.SaveCommand.ExecuteAsync();

        Assert.Empty(sourceOnlyVm.EffectiveSaveDirectoryDisplay);
        Assert.Null(sourceOnlySave.LastDirectory);
    }

    [Fact]
    public async Task ExplicitSaveDirectoryDoesNotMutateConfiguredSaveDirectory()
    {
        var configured = Path.GetFullPath("out");
        var store = new FakeSettingsStore(new AppSettings(SavingPath: configured, Language: "en-US"));
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save, settingsStore: store);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.SaveCommand.ExecuteAsync("new-out");

        Assert.Equal(Path.GetFullPath("new-out"), save.LastDirectory);
        Assert.Equal(configured, vm.SaveDirectory);
        Assert.Equal(configured, store.Current.Application.SavingPath);
    }

    [Fact]
    public async Task FailedExplicitSaveDirectoryDoesNotMutateConfiguredSaveDirectory()
    {
        var configured = Path.GetFullPath("out");
        var store = new FakeSettingsStore(new AppSettings(SavingPath: configured, Language: "en-US"));
        var save = new FakeSaveService { Result = new ChapterExportResult(false, string.Empty, string.Empty, []) };
        var vm = CreateViewModel(saveService: save, settingsStore: store);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.SaveCommand.ExecuteAsync("bad-out");

        Assert.Equal(Path.GetFullPath("bad-out"), save.LastDirectory);
        Assert.Equal(configured, store.Current.Application.SavingPath);
        Assert.Equal(configured, vm.SaveDirectory);
    }

    [Fact]
    public async Task SaveStatusPrefersSavedDiagnosticPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var save = new FakeSaveService
        {
            Result = new ChapterExportResult(
                true,
                "ok",
                ".txt",
                [
                    new ChapterDiagnostic(DiagnosticSeverity.Info, ChapterDiagnosticCode.OrderShiftNormalized, "shifted"),
                    new ChapterDiagnostic(
                        DiagnosticSeverity.Info,
                        ChapterDiagnosticCode.Saved,
                        Path.Combine(directory, "movie.txt"),
                        Arguments: new Dictionary<string, object?> { ["path"] = Path.Combine(directory, "movie.txt") })
                ])
        };
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync(Path.Combine(directory, "movie.txt"));
        await vm.SaveCommand.ExecuteAsync();

        Assert.Contains(Path.Combine(directory, "movie.txt"), vm.StatusText, StringComparison.Ordinal);
        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task UiLanguagePersistsThroughSettingsStore()
    {
        var store = new FakeSettingsStore(new AppSettings(Language: string.Empty));
        var vm = CreateViewModel(settingsStore: store);

        await vm.ToolSession.Preferences.SaveUiLanguageAsync("en-US", TestContext.Current.CancellationToken);

        Assert.Equal("en-US", vm.UiLanguage);
        Assert.Equal("en-US", store.Current.Application.Language);
    }

    [Fact]
    public async Task BlankUiLanguageFallsBackToSimplifiedChinese()
    {
        var store = new FakeSettingsStore(new AppSettings(Language: string.Empty));
        var localizer = new AppLocalizationManager("en-US");
        var vm = CreateViewModel(settingsStore: store, localizer: localizer);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);

        Assert.Equal("zh-CN", vm.UiLanguage);
        Assert.Equal("zh-CN", localizer.CurrentCultureName);
    }

    [Fact]
    public async Task LocalizedStatusRefreshesAfterLanguageSwitch()
    {
        var localizer = new AppLocalizationManager("en-US");
        var vm = CreateViewModel(localizer: localizer);

        await vm.LoadCommand.ExecuteAsync("movie.txt");

        Assert.Equal("Loaded 1 chapter", vm.StatusText);
        localizer.SetCulture("ja-JP");

        Assert.Equal("1 個のチャプターを読み込みました", vm.StatusText);
    }

    [Fact]
    public void InitialStatusRefreshesAfterLanguageSwitch()
    {
        var localizer = new AppLocalizationManager("en-US");
        var vm = CreateViewModel(localizer: localizer);

        Assert.Equal("Ready", vm.StatusText);

        localizer.SetCulture("zh-CN");

        Assert.Equal("就绪", vm.StatusText);
    }

    [Fact]
    public void UnconfiguredOutputDirectoryIsDisplayedAsEmpty()
    {
        var vm = CreateViewModel();

        Assert.Empty(vm.EffectiveSaveDirectoryDisplay);
    }

    [Fact]
    public async Task DiagnosticLogsCaptureSeverityAndStructuredState()
    {
        var diagnostic = new ChapterDiagnostic(DiagnosticSeverity.Warning, ChapterDiagnosticCode.PartialParse, "stopped", "line 5", "tail");
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.Zero, "Intro"))) with
        {
            Diagnostics = [diagnostic]
        }), logService: log);

        await vm.LoadCommand.ExecuteAsync("movie.txt");

        var entry = Assert.Single(log.Entries, static item =>
            item.Event.Name == "Load.Diagnostic" && item.Message.StartsWith("Load diagnostic:", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(entry.Properties!, static p => p.Name == "code" && p.Value.ToDisplayString() == "Parse.Partial");
        Assert.Equal("tail", entry.Detail);
    }

    [Fact]
    public async Task LoadLuaExpressionScriptAsyncReportsCompileDiagnosticToLog()
    {
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(logService: log);
        vm.Expression = "t + 5";
        vm.ExpressionSourceName = "previous.lua";
        var scriptPath = Path.Combine(Path.GetTempPath(), $"chaptertool-{Guid.NewGuid():N}.lua");
        await File.WriteAllTextAsync(scriptPath, "return (");
        try
        {
            var diagnostic = await vm.ToolSession.Expression.LoadScriptAsync(
                new ChapterTextDocument(Path.GetFileName(scriptPath), await File.ReadAllBytesAsync(scriptPath)),
                CancellationToken.None);

            Assert.NotNull(diagnostic);
            Assert.Equal(ChapterDiagnosticCode.InvalidExpressionLuaCompile, diagnostic.Code);
            Assert.Equal("t + 5", vm.Expression);
            Assert.Equal("previous.lua", vm.ExpressionSourceName);
            Assert.Contains(log.Entries, static entry =>
                entry.Event.Name == "Lua expression script.Diagnostic"
                && entry.Message.StartsWith("Lua expression script diagnostic:", StringComparison.Ordinal)
                && entry.Properties is not null
                && entry.Properties.Any(static p => p.Name == "code" && p.Value.ToDisplayString() == "LuaExpression.CompileFailed"));
        }
        finally
        {
            File.Delete(scriptPath);
        }
    }
}
