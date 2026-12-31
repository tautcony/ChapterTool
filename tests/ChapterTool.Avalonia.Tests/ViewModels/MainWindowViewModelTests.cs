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
    public void StartsWithoutSource()
    {
        var vm = CreateViewModel();

        Assert.Equal(string.Empty, vm.CurrentPath);
        Assert.Empty(vm.Rows);
        Assert.False(vm.IsClipSelectionVisible);
        Assert.False(vm.IsAdvancedPanelExpanded);
        Assert.Equal(ChapterExportFormat.Txt, vm.SaveFormat);
        Assert.False(vm.SaveCommand.CanExecute());
    }

    [Theory]
    [InlineData("round", Core.Editing.FrameDisplayMode.Round, true)]
    [InlineData("decimal-places", Core.Editing.FrameDisplayMode.DecimalPlaces, false)]
    [InlineData("full-precision", Core.Editing.FrameDisplayMode.FullPrecision, false)]
    public async Task Startup_initializes_frame_display_from_saved_preference(
        string savedMode,
        Core.Editing.FrameDisplayMode expectedMode,
        bool expectedRoundFrames)
    {
        var store = new FakeSettingsStore(new AppSettings(
            FrameDisplayMode: savedMode,
            FrameDecimalPlaces: 6,
            ShowRepeatingFrameDecimals: true));
        var vm = CreateViewModel(settingsStore: store);

        await vm.LoadSettingsAsync(CancellationToken.None);

        Assert.Equal(expectedRoundFrames, vm.RoundFrames);
        Assert.Equal(expectedMode, vm.EditingOptions.FrameDisplay);
        Assert.Equal(6, vm.EditingOptions.FrameDecimalPlaces);
        Assert.True(vm.ShowRepeatingFrameDecimals);
        Assert.Equal(savedMode, store.Current.Application.FrameDisplayMode);
    }

    [Fact]
    public async Task Main_window_rounding_toggle_is_session_only()
    {
        var store = new FakeSettingsStore(new AppSettings(
            FrameDisplayMode: "full-precision",
            FrameDecimalPlaces: 6));
        var vm = CreateViewModel(settingsStore: store);

        await vm.LoadSettingsAsync(CancellationToken.None);
        vm.RoundFrames = true;

        Assert.Equal(Core.Editing.FrameDisplayMode.Round, vm.EditingOptions.FrameDisplay);
        Assert.Equal("full-precision", store.Current.Application.FrameDisplayMode);

        vm.RoundFrames = false;

        Assert.Equal(Core.Editing.FrameDisplayMode.FullPrecision, vm.EditingOptions.FrameDisplay);
        Assert.Equal("full-precision", store.Current.Application.FrameDisplayMode);
    }

    [Fact]
    public void ConstructsDocumentedCommands()
    {
        var vm = CreateViewModel();

        Assert.NotNull(vm.LoadCommand);
        Assert.NotNull(vm.ReloadCommand);
        Assert.NotNull(vm.AppendMplsCommand);
        Assert.NotNull(vm.DropPathLoadCommand);
        Assert.NotNull(vm.SaveCommand);
        Assert.NotNull(vm.RefreshCommand);
        Assert.NotNull(vm.ChangeFpsCommand);
        Assert.NotNull(vm.SelectClipCommand);
        Assert.NotNull(vm.CombineCommand);
        Assert.NotNull(vm.EditTimeCommand);
        Assert.NotNull(vm.EditNameCommand);
        Assert.NotNull(vm.EditFrameCommand);
        Assert.NotNull(vm.DeleteCommand);
        Assert.NotNull(vm.InsertCommand);
        Assert.NotNull(vm.PreviewCommand);
        Assert.NotNull(vm.LogCommand);
        Assert.NotNull(vm.SettingsCommand);
        Assert.NotNull(vm.LanguageCommand);
        Assert.NotNull(vm.ExpressionCommand);
        Assert.NotNull(vm.TemplateNamesCommand);
        Assert.NotNull(vm.ZonesCommand);
        Assert.NotNull(vm.ForwardShiftCommand);
        Assert.NotNull(vm.OpenRelatedMediaCommand);
    }

    private static async Task<(SessionHistoryNodeSnapshot Node, HistoryNodeDetails Details)> CurrentHistoryDetailsAsync(
        MainWindowViewModel viewModel)
    {
        var history = viewModel.ToolSession.History;
        var snapshot = Assert.IsType<SessionHistorySnapshot>(history.Snapshot);
        var node = Assert.Single(snapshot.Nodes, entry => entry.Id == snapshot.CursorId);
        var outcome = await history.InspectAsync(node.Id, TestContext.Current.CancellationToken);
        Assert.Equal(HistoryInspectionOutcomeKind.Available, outcome.Kind);
        Assert.NotNull(outcome.Details);
        return (node, outcome.Details!);
    }

    private static async Task<ChapterTextDocument> ReadTemplateDocumentAsync(string path) =>
        new(Path.GetFileName(path), await File.ReadAllBytesAsync(path));

    private static MainWindowViewModel CreateViewModel(
        IChapterLoadService? loadService = null,
        FakeSaveService? saveService = null,
        FakeWindowService? windowService = null,
        IApplicationLogService? logService = null,
        IShellService? shellService = null,
        ISettingsStore<ChapterToolSettings>? settingsStore = null,
        IAppLocalizer? localizer = null,
        IRuntimeCapabilities? capabilities = null)
    {
        logService ??= new ApplicationLogPanelProvider();
        var formatter = new ChapterTimeFormatter();
        var expressionEngine = new LuaExpressionScriptService();
        var effectiveLoadService = loadService ?? new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.Zero, "Intro"))));

        return new MainWindowViewModel(
            new DesktopChapterSourceLoader(effectiveLoadService),
            saveService ?? new FakeSaveService(),
            new ChapterEditingService(formatter),
            new ChapterSegmentService(),
            windowService ?? new FakeWindowService(),
            formatter,
            logService,
            TestApplicationLogger.Create<MainWindowViewModel>(logService),
            new FrameRateService(),
            localizer ?? new AppLocalizationManager("en-US"),
            expressionEngine,
            new ChapterExportService(formatter),
            shellService,
            settingsStore,
            capabilities: capabilities);
    }

    private static ChapterSet Info(ChapterImportFormat sourceType, string sourceName, params Chapter[] chapters) =>
        new(sourceName, sourceName, sourceType, FrameRateValue.Rational(24, 1), chapters.Last().StartTime, chapters);

    private static ChapterSet InfoWithDuration(ChapterImportFormat sourceType, string sourceName, TimeSpan duration, params Chapter[] chapters) =>
        new(sourceName, sourceName, sourceType, FrameRateValue.Rational(24, 1), duration, chapters);

    private static ChapterImportResult ImportResult(string path, params ChapterSet[] infos)
    {
        var entries = infos.Select((info, index) => new ChapterImportEntry($"entry-{index}", info.SourceName ?? info.Title, info)).ToArray();
        return new ChapterImportResult(true, [new ChapterImportSource(path, entries)], []);
    }

    private sealed class FakeLoadService(params ChapterImportResult[] results) : IChapterLoadService
    {
        private readonly Queue<ChapterImportResult> results = new(results);

        public Action<IChapterImportProgressReporter?>? OnLoad { get; init; }

        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken)
        {
            return LoadAsync(path, progress: null, cancellationToken);
        }

        public ValueTask<ChapterImportResult> LoadAsync(string path, IChapterImportProgressReporter? progress, CancellationToken cancellationToken)
        {
            if (results.Count == 0)
            {
                throw new InvalidOperationException("FakeLoadService has no more results queued.");
            }

            OnLoad?.Invoke(progress);
            var result = results.Count == 1 ? results.Peek() : results.Dequeue();
            return ValueTask.FromResult(result);
        }
    }

    private sealed class AsyncLoadService(ChapterImportResult result) : IChapterLoadService
    {
        public bool CompletedAfterAwait { get; private set; }

        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken)
        {
            return LoadAsync(path, progress: null, cancellationToken);
        }

        public async ValueTask<ChapterImportResult> LoadAsync(string path, IChapterImportProgressReporter? progress, CancellationToken cancellationToken)
        {
            await Task.Yield();
            progress?.Report(new ChapterImportProgress(ChapterImportProgressPhase.ParsingChapters, 0.25));
            CompletedAfterAwait = true;
            return result;
        }
    }

    private sealed class ControlledLoadService(IReadOnlyDictionary<string, ChapterImportResult> results) : IChapterLoadService
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource> started = new(StringComparer.Ordinal);
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<ChapterImportResult>> completions = new(StringComparer.Ordinal);
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IChapterImportProgressReporter?> progressReporters = new(StringComparer.Ordinal);

        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken)
        {
            return LoadAsync(path, progress: null, cancellationToken);
        }

        public async ValueTask<ChapterImportResult> LoadAsync(string path, IChapterImportProgressReporter? progress, CancellationToken cancellationToken)
        {
            var key = Key(path);
            var startedSource = SourceFor(started, key);
            var completion = CompletionFor(key);
            progressReporters[key] = progress;
            startedSource.TrySetResult();
            progress?.Report(new ChapterImportProgress(ChapterImportProgressPhase.ParsingChapters, 0.25));
            await using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            return await completion.Task;
        }

        public Task WaitForRequestAsync(string path) => SourceFor(started, Key(path)).Task;

        public void Complete(string path)
        {
            var key = Key(path);
            CompletionFor(key).TrySetResult(results[key]);
        }

        public void ReportProgress(string path, ChapterImportProgress progress)
        {
            var key = Key(path);
            if (!progressReporters.TryGetValue(key, out var reporter) || reporter is null)
            {
                throw new InvalidOperationException($"No progress reporter captured for '{path}'.");
            }

            reporter.Report(progress);
        }

        private TaskCompletionSource<ChapterImportResult> CompletionFor(string path) =>
            completions.GetOrAdd(path, static _ => new TaskCompletionSource<ChapterImportResult>(TaskCreationOptions.RunContinuationsAsynchronously));

        private static string Key(string path) => Path.GetFileName(path);

        private static TaskCompletionSource SourceFor(
            System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource> sources,
            string path) =>
            sources.GetOrAdd(path, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private sealed class FakeSaveService : IChapterSaveService
    {
        public ChapterSet? LastInfo { get; private set; }

        public ChapterSerializationOptions? LastOptions { get; private set; }

        public string? LastDirectory { get; private set; }

        public ChapterExportResult Result { get; init; } = new(true, "ok", ".txt", []);

        public ValueTask<ChapterExportResult> SaveAsync(ChapterSet info, ChapterSerializationOptions options, string? directory, CancellationToken cancellationToken, string? sourcePath = null)
        {
            LastInfo = info;
            LastOptions = options;
            LastDirectory = directory;
            return ValueTask.FromResult(Result);
        }
    }

    private sealed class FakeWindowService : IAuxiliaryToolHost
    {
        public List<string> Opened { get; } = [];

        public ValueTask<AuxiliaryToolResult> OpenAsync(ToolId toolId, AuxiliaryToolRequest request, CancellationToken cancellationToken)
        {
            Opened.Add(toolId.Value);
            return ValueTask.FromResult(new AuxiliaryToolResult(AuxiliaryToolResultKind.Opened, toolId));
        }

        public ValueTask<AuxiliaryToolResult> CloseAsync(ToolId toolId, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuxiliaryToolResult(AuxiliaryToolResultKind.Closed, toolId));

        public void Dispose()
        {
        }
    }

    private sealed class FakeShellService : IShellService
    {
        public List<string> Opened { get; } = [];

        public List<string> RevealedInFolder { get; } = [];

        public List<string> TerminalsOpened { get; } = [];

        public ValueTask OpenAsync(string target, CancellationToken cancellationToken)
        {
            Opened.Add(target);
            return ValueTask.CompletedTask;
        }

        public ValueTask RevealInFolderAsync(string filePath, CancellationToken cancellationToken)
        {
            RevealedInFolder.Add(filePath);
            return ValueTask.CompletedTask;
        }

        public ValueTask OpenTerminalAsync(string directoryPath, CancellationToken cancellationToken)
        {
            TerminalsOpened.Add(directoryPath);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeSettingsStore(AppSettings initial) : ISettingsStore<ChapterToolSettings>
    {
        public ChapterToolSettings Current { get; set; } = new() { Application = initial };

        public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken) => ValueTask.FromResult(Current);

        public ValueTask SaveAsync(ChapterToolSettings settings, CancellationToken cancellationToken)
        {
            Current = settings;
            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(
            Func<ChapterToolSettings, ChapterToolSettings> update,
            CancellationToken cancellationToken)
        {
            Current = update(Current);
            return ValueTask.CompletedTask;
        }
    }
}
