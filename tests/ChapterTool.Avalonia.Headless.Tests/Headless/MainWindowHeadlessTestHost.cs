using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.Services;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views;
using ChapterTool.Avalonia.Views;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Transform;
using ChapterTool.Core.Transform.Expressions.Lua;
using ChapterTool.Infrastructure.Platform;
using ChapterTool.TestSupport;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

internal sealed class MainWindowHeadlessTestHost : IDisposable
{
    private static readonly ConditionalWeakTable<Window, object> InitialLayouts = new();
    private readonly ApplicationLogPanelProvider logService;
    private readonly AvaloniaLocalizationResourceAdapter localizationAdapter;

    public MainWindowHeadlessTestHost(
        ChapterImportResult? loadResult = null,
        AppLocalizationManager? localizer = null,
        AppSettings? appSettings = null,
        ThemeSettings? themeSettings = null,
        IShellService? shellService = null,
        FontSettings? fontSettings = null)
        : this(
            loadResult is null
                ? [ImportResult("movie.txt", Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro"))]
                : [loadResult],
            localizer,
            appSettings,
            themeSettings,
            shellService,
            fontSettings)
    {
    }

    public MainWindowHeadlessTestHost(
        IReadOnlyList<ChapterImportResult> loadResults,
        AppLocalizationManager? localizer = null,
        AppSettings? appSettings = null,
        ThemeSettings? themeSettings = null,
        IShellService? shellService = null,
        FontSettings? fontSettings = null)
    {
        Localizer = localizer ?? new AppLocalizationManager("en-US");
        localizationAdapter = new AvaloniaLocalizationResourceAdapter(Localizer);
        LoadService = new FakeLoadService(loadResults.Count == 0
            ? [ImportResult("movie.txt", Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro"))]
            : loadResults);
        SaveService = new FakeSaveService();
        WindowService = new FakeWindowService();
        FilePickerService = new FakeFilePickerService();
        SettingsPickerService = new FakeSettingsPickerService();
        SettingsStore = new FakeSettingsStore(new ChapterToolSettings
        {
            Application = appSettings ?? new AppSettings(Language: "en-US"),
            Theme = themeSettings ?? ThemeSettings.Default,
            Font = fontSettings ?? FontSettings.Default,
        });
        FontFamilyCatalog = new AvaloniaFontFamilyCatalog(["ChapterTool UI Test", "ChapterTool Mono Test"]);
        FontApplicationService = new AvaloniaFontApplicationService(FontFamilyCatalog);
        ShellService = shellService ?? new FakeShellService();
        logService = new ApplicationLogPanelProvider();
        var formatter = new ChapterTimeFormatter();
        var expressionEngine = new LuaExpressionScriptService();
        ViewModel = new MainWindowViewModel(
            new DesktopChapterSourceLoader(LoadService),
            SaveService,
            new ChapterEditingService(formatter),
            new ChapterSegmentService(),
            WindowService,
            formatter,
            logService,
            TestApplicationLogger.Create<MainWindowViewModel>(logService),
            new FrameRateService(),
            Localizer,
            expressionEngine,
            new ChapterExportService(formatter),
            ShellService,
            SettingsStore);
        MainView = new MainView(ViewModel, _ => FilePickerService);

        // Headless tests cannot interact with the native confirmation dialog. Keep
        // replacement workflows moving and test cancellation through the injected
        // ViewModel callback in the non-Headless suite.
        ViewModel.SessionReplacementConfirmation = (_, _) => ValueTask.FromResult(
            new SessionReplacementResult(SessionReplacementAction.Continue));
        Window = new MainWindow(MainView, "ChapterTool Test");
    }

    public MainWindow Window { get; }

    public MainView MainView { get; }

    public MainWindowViewModel ViewModel { get; }

    public AppLocalizationManager Localizer { get; }

    public FakeLoadService LoadService { get; }

    public FakeSaveService SaveService { get; }

    public FakeWindowService WindowService { get; }

    public FakeFilePickerService FilePickerService { get; }

    public FakeSettingsPickerService SettingsPickerService { get; }

    public FakeSettingsStore SettingsStore { get; }

    public IFontFamilyCatalog FontFamilyCatalog { get; }

    public IFontApplicationService FontApplicationService { get; }

    public IShellService ShellService { get; }

    public IApplicationLogService LogService => logService;

    public static ChapterImportResult ImportResult(string path, params ChapterImportEntry[] entries) =>
        new(true, [new ChapterImportSource(path, entries)], []);

    public static ChapterImportResult ImportResult(string path, int defaultEntryIndex, params ChapterImportEntry[] entries) =>
        new(true, [new ChapterImportSource(path, entries, defaultEntryIndex)], []);

    public static ChapterImportEntry Entry(ChapterImportFormat sourceType,  string sourceName, params string[] chapterNames)
    {
        var chapters = chapterNames.Length == 0
            ? [new Chapter(1, TimeSpan.Zero, "Intro")]
            : chapterNames
                .Select((name, index) => new Chapter(index + 1, TimeSpan.FromSeconds(index * 10), name))
                .ToArray();
        var duration = chapters.Length == 0 ? TimeSpan.Zero : chapters[^1].StartTime;
        var info = new ChapterSet(sourceName, sourceName, sourceType, FrameRateValue.Rational(24, 1), duration, chapters);
        return new ChapterImportEntry(sourceName, sourceName, info);
    }

    public static ChapterImportEntry OptionWithMedia(ChapterImportFormat sourceType,  string sourceName, ReferencedMediaFile referencedMedia, params string[] chapterNames)
    {
        var entry = Entry(sourceType, sourceName, chapterNames);
        return entry with { ReferencedMediaFiles = [referencedMedia] };
    }

    public async ValueTask LoadAsync(string path)
    {
        await LayoutAsync();
        FilePickerService.SourcePath = path;
        await MainView.BrowseAndLoadCommand.ExecuteAsync();
        await LayoutAsync();
    }

    public async ValueTask LayoutAsync(double width = 800, double height = 600)
    {
        Window.Show();
        Window.Width = width;
        Window.Height = height;
        await ExecuteLayoutAsync(Window);
    }

    public static async ValueTask ExecuteLayoutAsync(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        var layoutManager = window.GetLayoutManager()
            ?? throw new InvalidOperationException("Window layout manager was not available.");
        if (!InitialLayouts.TryGetValue(window, out _))
        {
            layoutManager.ExecuteInitialLayoutPass();
            InitialLayouts.Add(window, new object());
        }

        layoutManager.ExecuteLayoutPass();
        Dispatcher.UIThread.RunJobs();
        await Task.Yield();
    }

    public static async ValueTask<Window> RenderToolAsync(Control view, object viewModel, double width = 760, double height = 520)
    {
        var window = new Window
        {
            Content = view,
            DataContext = viewModel,
            Width = width,
            Height = height
        };
        window.Closed += (_, _) =>
        {
            window.Content = null;
            window.DataContext = null;
        };
        window.Show();
        await ExecuteLayoutAsync(window);
        return window;
    }

    public static void CaptureRenderedFrame(Window window, string relativePath)
    {
        var path = Path.Combine(RepositoryRoot(), relativePath);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var width = Math.Max(1, (int)Math.Ceiling(window.Bounds.Width));
        var height = Math.Max(1, (int)Math.Ceiling(window.Bounds.Height));
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        bitmap.Render(window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    public static async ValueTask CloseWindowAsync(Window window)
    {
        window.Close();
        window.Content = null;
        window.DataContext = null;
        Dispatcher.UIThread.RunJobs();
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
    }

    public T RequiredControl<T>(string name)
        where T : Control =>
        MainView.FindControl<T>(name)
        ?? Window.FindControl<T>(name)
        ?? throw new InvalidOperationException($"Control '{name}' was not found.");

    public static T RequiredDescendant<T>(Control scope, Func<T, bool> predicate, string description)
        where T : Control =>
        scope.GetVisualDescendants().OfType<T>().FirstOrDefault(predicate)
        ?? throw new InvalidOperationException($"Expected descendant control was not found: {description}.");

    public static IReadOnlyList<T> Descendants<T>(Control scope)
        where T : Control =>
        [.. scope.GetVisualDescendants().OfType<T>()];

    public bool ContainsRenderedText(string text) =>
        ContainsRenderedText(Window, text);

    public static bool ContainsRenderedText(Control scope, string text) =>
        RenderedTexts(scope).Any(rendered => string.Equals(rendered, text, StringComparison.Ordinal));

    public static bool ContainsRenderedTextStatic(Control scope, string text) =>
        RenderedTextsStatic(scope).Any(rendered => string.Equals(rendered, text, StringComparison.Ordinal));

    public static IReadOnlyList<string> RenderedTexts(Control scope) => RenderedTextsStatic(scope);

    public static IReadOnlyList<string> RenderedTextsStatic(Control scope) =>
        scope
            .GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(static block => block is { IsVisible: true, Bounds: { Width: > 0, Height: > 0 } })
            .Select(static block => !string.IsNullOrEmpty(block.Text)
                ? block.Text
                : string.Concat(block.Inlines?.OfType<Run>().Select(static run => run.Text) ?? Enumerable.Empty<string>()))
            .Where(static text => !string.IsNullOrWhiteSpace(text))
            .ToArray()!;

    public static string DescribeRenderedTexts(Control scope) =>
        RenderedTexts(scope)
            .Aggregate(string.Empty, static (current, text) => string.IsNullOrEmpty(current) ? text : current + Environment.NewLine + text);

    public async ValueTask FocusAndPressAsync(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        Window.Focus();
        MainView.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            KeyModifiers = modifiers,
            Source = MainView
        });
        await LayoutAsync(Window.Width, Window.Height);
    }

    public static MenuItem RequiredFlyoutMenuItem(SplitButton button, string name)
    {
        if (button.Flyout is not MenuFlyout flyout)
        {
            throw new InvalidOperationException($"Control '{button.Name}' does not have a menu flyout.");
        }

        flyout.ShowAt(button);
        try
        {
            Dispatcher.UIThread.RunJobs();
            return flyout.Items
                .OfType<MenuItem>()
                .FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"Menu item '{name}' was not found on '{button.Name}'.");
        }
        finally
        {
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();
        }
    }

    public static MenuItem RequiredMenuItem(Control control, string name)
    {
        var menu = control.ContextMenu ?? throw new InvalidOperationException($"Control '{control.Name}' does not have a context menu.");
        menu.PlacementTarget = control;
        menu.Open();
        try
        {
            Dispatcher.UIThread.RunJobs();
            return menu.Items
                .OfType<MenuItem>()
                .FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"Menu item '{name}' was not found on '{control.Name}'.");
        }
        finally
        {
            menu.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    public void SelectRows(params int[] indexes)
    {
        var grid = RequiredControl<DataGrid>("ChapterGrid");
        grid.SelectedItems.Clear();
        foreach (var index in indexes)
        {
            grid.SelectedItems.Add(ViewModel.Rows[index]);
        }

        ViewModel.UpdateSelectedRows(indexes.ToHashSet());
    }

    public static string RepositoryRoot() => TestRepository.Root;

    public void Dispose()
    {
        localizationAdapter.Dispose();
        ViewModel.EndDocumentSession();
        Window.Close();
        Window.Content = null;
        Dispatcher.UIThread.RunJobs();
    }

    internal sealed class FakeLoadService(IReadOnlyList<ChapterImportResult> results) : IChapterLoadService
    {
        private readonly Queue<ChapterImportResult> results = new(results);

        public List<string> Paths { get; } = [];

        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken)
        {
            Paths.Add(path);
            if (results.Count == 0)
            {
                throw new InvalidOperationException("FakeLoadService has no more results queued.");
            }

            var result = results.Count == 1 ? results.Peek() : results.Dequeue();
            return ValueTask.FromResult(result);
        }
    }

    internal sealed class FakeSaveService : IChapterSaveService
    {
        public Func<ChapterSet, ChapterSerializationOptions, string?, CancellationToken, ValueTask<ChapterExportResult>>? Handler { get; set; }

        public ChapterSet? LastInfo { get; private set; }

        public ChapterSerializationOptions? LastOptions { get; private set; }

        public string? LastDirectory { get; private set; }

        public int Calls { get; private set; }

        public ValueTask<ChapterExportResult> SaveAsync(
            ChapterSet info,
            ChapterSerializationOptions options,
            string? directory,
            CancellationToken cancellationToken,
            string? sourcePath = null)
        {
            Calls++;
            LastInfo = info;
            LastOptions = options;
            LastDirectory = directory;
            if (Handler is not null)
            {
                return Handler(info, options, directory, cancellationToken);
            }

            return ValueTask.FromResult(new ChapterExportResult(true, "ok", ".txt", []));
        }
    }

    internal sealed class FakeWindowService : IAuxiliaryToolHost
    {
        public List<string> Opened { get; } = [];

        public List<AuxiliaryToolRequest> Requests { get; } = [];

        public ValueTask<AuxiliaryToolResult> OpenAsync(ToolId toolId, AuxiliaryToolRequest request, CancellationToken cancellationToken)
        {
            Opened.Add(toolId.Value);
            Requests.Add(request);
            return ValueTask.FromResult(new AuxiliaryToolResult(AuxiliaryToolResultKind.Opened, toolId));
        }

        public ValueTask<AuxiliaryToolResult> CloseAsync(ToolId toolId, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuxiliaryToolResult(AuxiliaryToolResultKind.Closed, toolId));

        public void Dispose()
        {
        }
    }

    internal sealed class FakeFilePickerService : IFilePickerService
    {
        public string? SourcePath { get; set; }

        public string? MplsPath { get; set; }

        public ChapterTextDocument? ChapterNameTemplate { get; set; }

        public ChapterTextDocument? LuaExpressionScript { get; set; }

        public int SourcePickCount { get; private set; }

        public ValueTask<string?> PickSourceAsync(CancellationToken cancellationToken)
        {
            SourcePickCount++;
            return ValueTask.FromResult(SourcePath);
        }

        public ValueTask<string?> PickMplsAsync(CancellationToken cancellationToken) => ValueTask.FromResult(MplsPath);

        public ValueTask<ChapterTextDocument?> PickChapterNameTemplateAsync(CancellationToken cancellationToken) => ValueTask.FromResult(ChapterNameTemplate);

        public ValueTask<ChapterTextDocument?> PickLuaExpressionScriptAsync(CancellationToken cancellationToken) => ValueTask.FromResult(LuaExpressionScript);

    }

    internal sealed class FakeSettingsPickerService : ISettingsPickerService
    {
        public string? DirectoryPath { get; set; }

        public string? ExecutablePath { get; set; }

        public ValueTask<string?> PickDirectoryAsync(string title, CancellationToken cancellationToken) => ValueTask.FromResult(DirectoryPath);

        public ValueTask<string?> PickExecutableAsync(string title, CancellationToken cancellationToken) => ValueTask.FromResult(ExecutablePath);
    }

    internal sealed class FakeSettingsStore(ChapterToolSettings current) : ISettingsStore<ChapterToolSettings>
    {
        public ChapterToolSettings Current { get; private set; } = current;

        public int Loads { get; private set; }

        public int Saves { get; private set; }

        public int Updates { get; private set; }

        public Exception? SaveFailure { get; set; }

        public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken)
        {
            Loads++;
            return ValueTask.FromResult(Current);
        }

        public ValueTask SaveAsync(ChapterToolSettings settings, CancellationToken cancellationToken)
        {
            Saves++;
            if (SaveFailure is not null)
            {
                return ValueTask.FromException(SaveFailure);
            }

            Current = settings;
            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(
            Func<ChapterToolSettings, ChapterToolSettings> update,
            CancellationToken cancellationToken)
        {
            Updates++;
            Current = update(Current);
            return ValueTask.CompletedTask;
        }
    }

    internal sealed class FakeShellService : IShellService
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
}

internal enum UiTestSize
{
    Default,
    Wide,
    Narrow
}
