using System.ComponentModel;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Contracts.Shortcuts;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Transform;
using ChapterTool.Core.Transform.Expressions.Lua;
using ChapterTool.Wasm.Services;
using ChapterTool.Wasm.Views;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Wasm;

[SupportedOSPlatform("browser")]
public sealed class App : Application
{
    private BrowserAppComposition? composition;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            var appComposition = new BrowserAppComposition();
            composition = appComposition;
            BrowserStartupView? startupView = null;
            startupView = new BrowserStartupView(() => appComposition.StartAsync(singleView, startupView));
            singleView.MainView = startupView;
        }

        base.OnFrameworkInitializationCompleted();

        if (ApplicationLifetime is ISingleViewApplicationLifetime browserLifetime
            && composition is BrowserAppComposition browserComposition)
        {
            _ = browserComposition.StartAsync(browserLifetime, browserLifetime.MainView as BrowserStartupView);
        }
    }
}

[SupportedOSPlatform("browser")]
internal sealed class BrowserAppComposition : IDisposable
{
    private readonly ApplicationLogPanelProvider logs = new();
    private readonly ILoggerFactory loggerFactory;
    private readonly BrowserInterop browserInterop = new();
    private readonly BrowserSettingsStore settingsStore;
    private readonly BrowserStartupSettingsLoader startupSettingsLoader;
    private readonly BrowserFileAccessAdapter fileAccess = new();
    private readonly BrowserPageCloseWarning pageCloseWarning;
    private readonly InViewSettingsCloseConfirmationPort settingsCloseConfirmation = new();
    private readonly BrowserFontFamilyCatalog fontFamilyCatalog = new();
    private readonly AvaloniaThemeApplicationService themeApplication = new();
    private readonly IFontApplicationService fontApplication;
    private readonly BrowserAppStartup startup = new();
    private readonly ChapterContentService content = new();
    private readonly IAppLocalizer localizer = new AppLocalizationManager();

    private ChapterToolSettings? startupSettings;
    private BrowserFontLoadCoordinator? fontLoadCoordinator;
    private EmbeddedAuxiliaryToolHost? toolHost;
    private BrowserChapterSourcePicker? sourcePicker;
    private EmbeddedToolPresenter? presenter;
    private MainWindowViewModel? viewModel;
    private MainView? mainView;
    private bool browserReady;
    private bool disposed;

    private ResourceDictionary? languageResources;

    public BrowserAppComposition()
    {
        settingsStore = new BrowserSettingsStore(browserInterop, BrowserInterop.GetBrowserLanguage());
        loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));
        startupSettingsLoader = new BrowserStartupSettingsLoader(
            settingsStore,
            exception => loggerFactory.CreateLogger<BrowserAppComposition>().LogWarning(
                exception,
                "Saved browser settings could not be read; the editable browser defaults remain active."),
            settingsStore.DefaultLanguage);
        pageCloseWarning = new BrowserPageCloseWarning(browserInterop);
        localizer.CultureChanged += OnCultureChanged;
        fontApplication = new AvaloniaFontApplicationService(
            fontFamilyCatalog,
            BrowserFontCollection.LatinUiFamily,
            BrowserFontCollection.MonospaceFamily,
            BrowserFontCollection.FontFamilyFor);
    }

    public Task StartAsync(ISingleViewApplicationLifetime lifetime, BrowserStartupView? startupView)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        startupView?.SetStatus("Starting browser application…");
        return startup.RunAsync(async () =>
        {
            try
            {
                await StartCoreAsync(lifetime, startupView);
                return browserReady;
            }
            catch (Exception exception)
            {
                loggerFactory.CreateLogger<BrowserAppComposition>().LogError(exception, "Browser application startup failed.");
                if (startupView is not null)
                {
                    lifetime.MainView = startupView;
                    startupView.SetFailure("ChapterTool could not start. Check your connection and retry.");
                }

                return false;
            }
        });
    }

    private async Task StartCoreAsync(ISingleViewApplicationLifetime lifetime, BrowserStartupView? startupView)
    {
        browserReady = false;
        startupView?.SetLoading();
        await browserInterop.SetBrowserReadyAsync(false, CancellationToken.None);
        startupSettings ??= await startupSettingsLoader.LoadAsync();
        localizer.SetCulture(startupSettings.Application.Language);
        if (languageResources is null)
        {
            ApplyLanguage();
        }

        themeApplication.Apply(startupSettings.Theme);

        fontLoadCoordinator ??= new BrowserFontLoadCoordinator(
            startupSettings.Font,
            LoadRequiredFontsAsync,
            LoadOptionalFontsAsync,
            fontApplication.Apply);

        var requiredFonts = await fontLoadCoordinator.EnsureRequiredFontsAsync();
        if (!requiredFonts.Succeeded)
        {
            loggerFactory.CreateLogger<BrowserAppComposition>().LogError(
                requiredFonts.Error,
                "Required browser fonts could not be loaded.");
            startupView?.SetFontFailure();
            return;
        }

        var savedFontPreferences = await fontLoadCoordinator.TryApplyDraftPreferencesAsync(startupSettings.Font);
        if (!savedFontPreferences.Succeeded)
        {
            loggerFactory.CreateLogger<BrowserAppComposition>().LogWarning(
                savedFontPreferences.Error,
                "Saved browser font preferences could not be applied; the browser fallback remains active.");
        }

        if (mainView is null)
        {
            CreateMainView(lifetime);
        }
        else
        {
            lifetime.MainView = mainView;
        }

        var activeMainView = mainView ?? throw new InvalidOperationException("The browser main view was not created.");
        var activeViewModel = viewModel ?? throw new InvalidOperationException("The browser view model was not created.");
        startupView?.SetStatus("Initializing the workspace…");
        await activeMainView.InitializeAsync(loadedSettings: startupSettings);
        startupView?.SetStatus("Completing browser startup…");
        await browserInterop.SetShortcutGesturesAsync(
            WasmShortcuts.Gestures(activeViewModel.ActiveShortcutMapping),
            CancellationToken.None);
        await UpdatePageCloseWarningAsync();
        await Dispatcher.UIThread.InvokeAsync(activeMainView.UpdateLayout, DispatcherPriority.Render);
        await browserInterop.SetBrowserReadyAsync(true, CancellationToken.None);
        browserReady = true;
    }

    private void OnCultureChanged(object? sender, EventArgs args) => ApplyLanguage();

    private void ApplyLanguage()
    {
        var culture = localizer.CurrentCultureName;
        BrowserInterop.SetDocumentLanguage(culture);

        // Publish one dictionary to avoid invalidating the entire browser view for each string.
        var resources = new ResourceDictionary();
        foreach (var (key, value) in AppLocalizationResources.Fallback)
        {
            resources[key] = value;
        }

        foreach (var (key, value) in AppLocalizationResources.All[culture])
        {
            resources[key] = value;
        }

        var dictionaries = Application.Current!.Resources.MergedDictionaries;
        dictionaries.Add(resources);
        if (languageResources is not null)
        {
            dictionaries.Remove(languageResources);
        }

        languageResources = resources;
    }

    private void CreateMainView(ISingleViewApplicationLifetime lifetime)
    {
        presenter = new EmbeddedToolPresenter();
        sourcePicker = new BrowserChapterSourcePicker(fileAccess);
        var filePicker = new BrowserFilePickerService(
            fileAccess,
            sourcePicker,
            (operation, diagnostics) => viewModel?.ReportSourceReadFailure(operation, diagnostics));
        var capabilities = BrowserHostEffects.Capabilities;
        var clipboard = new BrowserClipboardService(browserInterop);
        var downloadAdapter = new BrowserChapterDownloadAdapter(new JavaScriptBrowserDownloadPort(browserInterop));
        var expressionEngine = new LuaExpressionScriptService();
        var expressionAuthoring = new ExpressionAuthoringService(expressionEngine);
        toolHost = new EmbeddedAuxiliaryToolHost(
            StandardToolCatalogFactory.Create(new BrowserApplicationLogExporter()),
            presenter,
            request => new ToolCreationContext(
                request.Session,
                localizer,
                settingsStore,
                themeApplication,
                new UnavailableSettingsPickerService(),
                new UnavailableExternalToolLocator(),
                new UnavailableShellService(),
                fontFamilyCatalog,
                fontApplication,
                string.Empty,
                expressionAuthoring,
                clipboard,
                FilePicker: filePicker,
                Capabilities: capabilities,
                CloseTool: request.CloseTool),
            settingsCloseConfirmation);

        var hostComposition = new AvaloniaHostDependencies(
            new WorkspaceHostServices(
                new BrowserChapterSourceLoader(content),
                new BrowserChapterSaveService(content, downloadAdapter),
                new ChapterEditingService(content.TimeFormatter),
                new ChapterSegmentService(),
                content.TimeFormatter,
                new FrameRateService(),
                expressionEngine,
                new ChapterExportService(content.TimeFormatter),
                expressionAuthoring),
            new HostEffectServices(
                logs,
                loggerFactory.CreateLogger<MainWindowViewModel>(),
                new UnavailableShellService()),
            new SettingsAppearanceServices(
                settingsStore,
                themeApplication,
                fontFamilyCatalog,
                fontApplication,
                new UnavailableExternalToolLocator(),
                string.Empty),
            new LocalizationServices(localizer),
            new RuntimeHostServices(capabilities),
            new AuxiliaryToolHostServices(toolHost, presenter)).Compose();

        viewModel = new MainWindowViewModel(hostComposition);
        BrowserFileDropBridge.SetReceiver(ReceiveDroppedFileAsync);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        mainView = new MainView(
            viewModel,
            _ => filePicker,
            presenter,
            useInViewSessionReplacement: true,
            settingsCloseConfirmation: settingsCloseConfirmation);
        BrowserLayoutObserver.Attach(mainView);
        lifetime.MainView = mainView;
    }

    private async Task<bool> ReceiveDroppedFileAsync(string fileJson)
    {
        if (!browserReady || presenter?.IsModal == true || viewModel is null || sourcePicker is null)
        {
            return false;
        }

        var result = await sourcePicker.ReadSourceAsync(
            () => ValueTask.FromResult<ChapterTool.Avalonia.UI.PlatformPorts.BrowserFileHandle?>(
                fileAccess.FromDropMetadata(fileJson)),
            CancellationToken.None);
        if (!result.Success || result.Source is null)
        {
            viewModel.ReportSourceReadFailure("Load", result.Diagnostics);
            return false;
        }

        await viewModel.DropPathLoadCommand.ExecuteAsync(result.Source);
        return true;
    }

    private async ValueTask LoadRequiredFontsAsync(CancellationToken cancellationToken)
    {
        var descriptors = await new BrowserFontManifestAdapter(browserInterop).ReadAsync(cancellationToken);
        var collection = await BrowserFontCollection.LoadAsync(
            descriptors,
            new BrowserFontByteAdapter(browserInterop).ReadAsync,
            cancellationToken: cancellationToken);
        var registrationDuration = collection.RegisterWith(FontManager.Current);
        fontFamilyCatalog.SetCollection(collection);
        try
        {
            var metrics = collection.LoadMetrics;
            await browserInterop.RecordRequiredFontMetricsAsync(
                metrics.ByteLoadMilliseconds,
                metrics.TypefaceDecodeMilliseconds,
                registrationDuration.TotalMilliseconds,
                metrics.ByteCount,
                metrics.FaceCount);
        }
        catch (IOException)
        {
            // Performance telemetry must not change required-font readiness or retry behavior.
        }
        catch (JSException)
        {
            // Performance telemetry must not change required-font readiness or retry behavior.
        }
    }

    private static ValueTask LoadOptionalFontsAsync(FontSettings preferences, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = FontSettings.Normalize(preferences);
        return ValueTask.CompletedTask;
    }

    private async void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainWindowViewModel.ActiveShortcutMapping) && viewModel is not null)
        {
            try
            {
                await browserInterop.SetShortcutGesturesAsync(
                    WasmShortcuts.Gestures(viewModel.ActiveShortcutMapping),
                    CancellationToken.None);
            }
            catch (IOException exception)
            {
                loggerFactory.CreateLogger<BrowserAppComposition>().LogWarning(exception, "Browser shortcut defaults could not be updated.");
            }
        }

        if (args.PropertyName is null
            or nameof(MainWindowViewModel.IsContentPreviewPending)
            or "Workspace.HasUnexportedChanges")
        {
            await UpdatePageCloseWarningAsync();
        }
    }

    private async Task UpdatePageCloseWarningAsync()
    {
        if (viewModel is null)
        {
            return;
        }

        try
        {
            await pageCloseWarning.SetDirtyAsync(
                viewModel.IsContentPreviewPending || viewModel.HasUnexportedContentAcrossTracks,
                CancellationToken.None);
        }
        catch (IOException exception)
        {
            loggerFactory.CreateLogger<BrowserAppComposition>().LogWarning(exception, "Browser page-close warning state could not be updated.");
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        localizer.CultureChanged -= OnCultureChanged;
        BrowserFileDropBridge.SetReceiver(null);
        if (viewModel is not null)
        {
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            viewModel.Dispose();
        }

        toolHost?.Dispose();
        pageCloseWarning.DisposeAsync().AsTask().GetAwaiter().GetResult();
        fileAccess.DisposeAsync().AsTask().GetAwaiter().GetResult();
        settingsStore.DisposeAsync().AsTask().GetAwaiter().GetResult();
        loggerFactory.Dispose();
        logs.Dispose();
    }
}
