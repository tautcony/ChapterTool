using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia.Input;
using Avalonia.Threading;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.PlatformPorts.SessionPorts;
using ChapterTool.Avalonia.UI.ViewModels.Tools;
using ChapterTool.Avalonia.UI.Workflows;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Contracts.Shortcuts;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Models;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;
using ChapterTool.Core.Transform.Expressions;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.ViewModels;

/// <summary>Coordinates the main window state, commands, and chapter workflows.</summary>
public sealed partial class MainWindowViewModel : ObservableViewModel, IDisposable
{
    private readonly IChapterEditingService editingService;
    private readonly DispatcherTimer expressionPreviewTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly IFrameRateService frameRateService;
    private readonly IChapterTimeFormatter timeFormatter;
    private readonly ChapterExportService exportService;
    private readonly IShellService? shellService;
    private readonly LoadSaveWorkflow loadSaveWorkflow;
    private readonly WorkspaceContentRows workspaceContentRows;
    private readonly StatusDiagnosticsPresenter statusDiagnosticsPresenter;
    private readonly DisplayOptionCoordinator displayOptionCoordinator;
    private readonly EventHandler cultureChangedHandler;
    private readonly ObservableCollection<SelectorDisplayOption> xmlLanguageDisplayOptions = [];

    private FrameRateOption? appliedFrameRateOption;
    private bool isRefreshingChapterNameModeOptions;
    private bool isApplyingContentPreview;
    private bool isNarrowPreviewLayout;
    private string chapterNameTemplateStatus;
    private string statusText;
    private ChapterContentPreview? pendingContentPreview;
    private string expressionPreviewText = string.Empty;
    private IReadOnlyList<HistoryEntryViewModel> historyEntries = [];
    private SessionHistorySnapshot? historySnapshot;

    private ChapterSet? CurrentInfo => Workspace.CurrentChapterSet;

    public MainWindowViewModel(AvaloniaHostComposition composition)
        : this(
            Valid(composition).Workspace.SourceLoader,
            composition.Workspace.SaveService,
            composition.Workspace.EditingService,
            composition.Workspace.SegmentService,
            composition.AuxiliaryTools.Host,
            composition.Workspace.Formatter,
            composition.Effects.LogService,
            composition.Effects.Logger,
            composition.Workspace.FrameRateService,
            composition.Localization.Localizer,
            composition.Workspace.ExpressionEngine,
            composition.Workspace.ExportService,
            composition.Effects.ShellService,
            composition.Settings.SettingsStore,
            composition.Workspace.ExpressionAuthoringService,
            composition.Runtime.Capabilities)
    {
    }

    private static AvaloniaHostComposition Valid(AvaloniaHostComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        composition.Validate();
        return composition;
    }

    public MainWindowViewModel(
        IChapterSourceLoader sourceLoader,
        IChapterSaveService saveService,
        IChapterEditingService editingService,
        ChapterSegmentService segmentService,
        IAuxiliaryToolHost auxiliaryToolHost,
        IChapterTimeFormatter formatter,
        IApplicationLogService logService,
        ILogger<MainWindowViewModel> logger,
        IFrameRateService frameRateService,
        IAppLocalizer localizer,
        IChapterExpressionEngine expressionEngine,
        ChapterExportService exportService,
        IShellService? shellService = null,
        ISettingsStore<ChapterToolSettings>? settingsStore = null,
        IExpressionAuthoringService? expressionAuthoringService = null,
        IRuntimeCapabilities? capabilities = null)
    {
        ArgumentNullException.ThrowIfNull(sourceLoader);
        ArgumentNullException.ThrowIfNull(saveService);
        ArgumentNullException.ThrowIfNull(editingService);
        ArgumentNullException.ThrowIfNull(segmentService);
        ArgumentNullException.ThrowIfNull(auxiliaryToolHost);
        ArgumentNullException.ThrowIfNull(formatter);
        ArgumentNullException.ThrowIfNull(logService);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(frameRateService);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(expressionEngine);
        ArgumentNullException.ThrowIfNull(exportService);

        this.editingService = editingService;
        this.AuxiliaryToolHost = auxiliaryToolHost;
        this.frameRateService = frameRateService;
        this.timeFormatter = formatter;
        this.ExpressionEngine = expressionEngine;
        this.exportService = exportService;
        this.Capabilities = capabilities ?? new RuntimeCapabilities(
            RuntimeSourceMode.LocalPath,
            RuntimeOutputMode.Directory,
            RuntimeSecondarySurfaceMode.NativeWindow,
            CanReadClipboard: true,
            CanWriteClipboard: true,
            CanConfigureExternalTools: true,
            CanRunExternalProcesses: true,
            CanOpenLocalPaths: true);
        this.LogService = logService;
        Localizer = localizer;

        // Production composition always supplies shell and settings. Null remains valid for unit tests only.
        this.shellService = shellService;
        this.SettingsStore = settingsStore;

        // Production injects the composition-owned authoring service. The fallback shares this engine instance.
        ExpressionAuthoringService = expressionAuthoringService ?? new ExpressionAuthoringService(this.ExpressionEngine);
        loadSaveWorkflow = new LoadSaveWorkflow(Workspace, saveService, sourceLoader);
        ClipEditingCoordinator = new ClipEditingCoordinator(Workspace, this.editingService, this.frameRateService);
        workspaceContentRows = new WorkspaceContentRows(Workspace, formatter);
        statusDiagnosticsPresenter = new StatusDiagnosticsPresenter(Localizer, logger, formatter, value => StatusText = value);
        displayOptionCoordinator = new DisplayOptionCoordinator(Localizer, this.frameRateService);
        var toolSession = new MainWindowToolSession(this);
        ToolSession = toolSession;
        chapterNameTemplateStatus = Localizer.GetString("Status.TemplateNotSelected");
        statusText = string.Empty;
        statusDiagnosticsPresenter.SetStatus("Status.Ready");
        RefreshXmlLanguageDisplayOptions(notify: false);
        RefreshChapterNameModeOptions();
        RefreshFrameRateDisplayOptions();
        cultureChangedHandler = (_, _) => RefreshLocalizedState();
        Localizer.CultureChanged += cultureChangedHandler;
        SelectedFrameRateOption = this.frameRateService.Options[0];
        ClipOptions.CollectionChanged += OnClipOptionsChanged;
        Rows.CollectionChanged += OnRowsChanged;

        InitializeCommands();
        expressionPreviewTimer.Tick += OnExpressionPreviewTimerTick;
        RefreshHistoryEntries();
    }

    public void Dispose()
    {
        expressionPreviewTimer.Stop();
        expressionPreviewTimer.Tick -= OnExpressionPreviewTimerTick;
        EndDocumentSession();
        Localizer.CultureChanged -= cultureChangedHandler;
        ClipOptions.CollectionChanged -= OnClipOptionsChanged;
        Rows.CollectionChanged -= OnRowsChanged;
    }

    /// <summary>Gets explicit workspace owning clip session, edit buffer, path, and revision.</summary>
    internal ChapterWorkspace Workspace { get; } = new();

    /// <summary>Gets session facade that owns the narrow ports used by auxiliary tools.</summary>
    public IWorkspaceToolSession ToolSession { get; }

    /// <summary>Gets host effects projected into shared command and visibility state.</summary>
    public IRuntimeCapabilities Capabilities { get; }

    public IAuxiliaryToolHost AuxiliaryToolHost { get; }

    internal IChapterExpressionEngine ExpressionEngine { get; }

    internal ChapterSet? CurrentChapterSet => CurrentInfo;

    internal ClipEditingCoordinator ClipEditingCoordinator { get; }

    internal ISettingsStore<ChapterToolSettings>? SettingsStore { get; }

    public ShortcutMapping ActiveShortcutMapping { get; private set; } = ShortcutMapping.Default;

    public string SaveShortcutGesture => ActiveShortcutMapping.RowGesture(ShortcutCatalog.SaveId) ?? string.Empty;

    public string ReloadShortcutGesture => ActiveShortcutMapping.RowGesture(ShortcutCatalog.ReloadId) ?? string.Empty;

    public string LogShortcutGesture => ActiveShortcutMapping.RowGesture(ShortcutCatalog.LogId) ?? string.Empty;

    public string PreviewShortcutGesture => ActiveShortcutMapping.RowGesture(ShortcutCatalog.PreviewId) ?? string.Empty;

    public KeyGesture? ReloadShortcutKeyGesture => ParseGesture(ReloadShortcutGesture);

    public KeyGesture? PreviewShortcutKeyGesture => ParseGesture(PreviewShortcutGesture);

    public void SetShortcutSettings(ShortcutSettings settings)
    {
        ActiveShortcutMapping = ShortcutMapping.Resolve(settings);
        OnPropertyChanged(nameof(ActiveShortcutMapping));
        OnPropertyChanged(nameof(SaveShortcutGesture));
        OnPropertyChanged(nameof(ReloadShortcutGesture));
        OnPropertyChanged(nameof(LogShortcutGesture));
        OnPropertyChanged(nameof(PreviewShortcutGesture));
        OnPropertyChanged(nameof(ReloadShortcutKeyGesture));
        OnPropertyChanged(nameof(PreviewShortcutKeyGesture));
        NotifyShortcutHintProperties();
    }

    private static KeyGesture? ParseGesture(string gesture) =>
        string.IsNullOrWhiteSpace(gesture) ? null : KeyGesture.Parse(gesture);

    internal void NotifyPropertyChanged(string propertyName) => OnPropertyChanged(propertyName);

    internal void SetUiErrorHandler(Func<Exception, ValueTask> errorHandler)
    {
        foreach (var command in AllCommands())
        {
            command.ErrorHandler = errorHandler;
        }
    }

    public string CurrentPath => Workspace.CurrentPath;

    public string DisplayPath => Workspace.DisplayPath;

    /// <summary>
    /// Gets or sets authoritative path text for the source path box and reload/load adapters.
    /// Updated by browse/drop and synchronized from successful loads.
    /// </summary>
    public string SourcePath
    {
        get;
        set => SetProperty(ref field, value);
    } = string.Empty;

    public ObservableCollection<ChapterRowViewModel> Rows { get; } = [];

    public bool IsChapterGridEmpty => Rows.Count == 0;

    public int ChapterCount => Rows.Count;

    public int SelectedRowCount => SelectedRowIndexes.Count;

    public string ChapterCountDisplay => Localizer.Format(ChapterCount == 1 ? "Main.ChapterCountSingular" : "Main.ChapterCount", new Dictionary<string, object?> { ["count"] = ChapterCount });

    public string ClipStructureActionText => Localizer.GetString(IsClipCombineChecked ? "Main.SplitByBoundaries" : "Main.Combine");

    public string SelectedRowCountDisplay => Localizer.Format("Status.SelectedRows", new Dictionary<string, object?> { ["0"] = SelectedRowCount });

    public string SourceDisplayText => string.IsNullOrWhiteSpace(SourcePath) ? string.Empty : Path.GetFileName(SourcePath);

    public bool IsTemplateFileApplicable => UseTemplateNames;

    public ObservableCollection<ChapterImportEntry> ClipOptions { get; } = [];

    public ObservableCollection<SelectorDisplayOption> ClipDisplayOptions { get; } = [];

    public ObservableCollection<SelectorDisplayOption> ChapterNameModeOptions { get; } = [];

    public ObservableCollection<SelectorDisplayOption> FrameRateDisplayOptions { get; } = [];

    public int SelectedClipIndex
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(RelatedMediaReferences));
                OnPropertyChanged(nameof(SelectedClipDisplayOption));
            }
        }
    }

    public SelectorDisplayOption? SelectedClipDisplayOption
    {
        get => SelectedClipIndex < 0 || SelectedClipIndex >= ClipDisplayOptions.Count
            ? null
            : ClipDisplayOptions[SelectedClipIndex];
        set
        {
            var index = value is null ? -1 : ClipDisplayOptions.IndexOf(value);
            if (index >= 0 && index != SelectedClipIndex)
            {
                SelectClip(index);
                NotifyStateChanged();
            }
        }
    }

    private HashSet<int> SelectedRowIndexes
    {
        get;
        set => SetProperty(ref field, value);
    } = [];

    private bool suppressFrameOptionsRefresh;

    public bool RoundFrames
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                if (value)
                {
                    EditingOptions = EditingOptions with { FrameDisplay = Core.Editing.FrameDisplayMode.Round };
                }
                else if (EditingOptions.FrameDisplay == Core.Editing.FrameDisplayMode.Round)
                {
                    EditingOptions = EditingOptions with { FrameDisplay = Core.Editing.FrameDisplayMode.FullPrecision };
                }
                OnFrameOptionsChangedFromBinding(invalidatePendingPreview: false);
            }
        }
    } = true;

    public bool ShowRepeatingFrameDecimals
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                RefreshFramePresentations();
                NotifyStateChanged();
            }
        }
    } = true;

    public decimal FrameAccuracyTolerance
    {
        get;
        set
        {
            var normalized = NormalizeFrameAccuracyTolerance(value);
            if (SetProperty(ref field, normalized))
            {
                InvalidatePendingContentPreview();
                RefreshRows();
            }
        }
    } = 0.15m;

    public ChapterEditingOptions EditingOptions { get; private set; } = ChapterEditingOptions.Default;

    internal void ApplyEditingOptions(ChapterEditingOptions? options)
    {
        var updatedOptions = options ?? ChapterEditingOptions.Default;
        if (EditingOptions == updatedOptions)
        {
            return;
        }

        EditingOptions = updatedOptions;
        RefreshFramePresentations();
    }

    public int SelectedFrameRateIndex
    {
        get;
        set
        {
            if (!SetProperty(ref field, value))
            {
                return;
            }

            if (!suppressFrameOptionsRefresh)
            {
                var entry = FrameRateOptionForComboIndex(value);
                if (entry is not null)
                {
                    SelectedFrameRateOption = entry;
                }
            }

            OnFrameOptionsChangedFromBinding();
        }
    } = 0;

    public bool IsClipSelectionVisible => ClipOptions.Count > 0 || IsClipCombineChecked;

    /// <summary>Gets a value indicating whether the clip session mode is combined.</summary>
    public bool IsClipCombineChecked => Workspace.ClipSession?.IsCombined == true;

    public bool IsAdvancedPanelExpanded
    {
        get;
        set => SetProperty(ref field, value);
    }

    public ChapterExportFormat SaveFormat
    {
        get
        {
            return Workspace.ExportPreferences.Format;
        }

        set
        {
            if (Workspace.ExportPreferences.SetFormat(value))
            {
                OnPropertyChanged();
                OnPropertyChanged(nameof(SaveFormatIndex));
                OnPropertyChanged(nameof(IsXmlLanguageEnabled));
            }
        }
    }

    public int SaveFormatIndex
    {
        get
        {
            var index = ChapterExportFormats.IndexOf(SaveFormat);
            return Math.Max(0, index);
        }

        set
        {
            SaveFormat = ChapterExportFormats.AtIndex(value);
        }
    }

    public IReadOnlyList<string> SaveFormatOptions { get; } =
        [.. ChapterExportFormats.All.Select(ChapterExportFormats.DisplayName)];

    public IReadOnlyList<string> XmlLanguageOptions { get; } =
        [.. XmlChapterLanguageCatalog.Languages.Select(static language => language.Code)];

    private IReadOnlyDictionary<string, int>? xmlLanguageIndexes;

    public IReadOnlyList<SelectorDisplayOption> XmlLanguageDisplayOptions => xmlLanguageDisplayOptions;

    public SelectorDisplayOption? SelectedXmlLanguageDisplayOption
    {
        get
        {
            var entries = XmlLanguageDisplayOptions;
            return XmlLanguageIndex < 0 || XmlLanguageIndex >= entries.Count
                ? null
                : entries[XmlLanguageIndex];
        }

        set
        {
            var index = value is null
                ? -1
                : XmlLanguageDisplayOptions.ToList().FindIndex(entry =>
                    string.Equals(entry.MainText, value.MainText, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                XmlLanguageIndex = index;
            }
        }
    }

    public string XmlLanguage
    {
        get
        {
            return Workspace.ExportPreferences.XmlLanguage;
        }

        set
        {
            if (Workspace.ExportPreferences.SetXmlLanguage(value))
            {
                OnPropertyChanged();
                OnPropertyChanged(nameof(XmlLanguageIndex));
                OnPropertyChanged(nameof(SelectedXmlLanguageDisplayOption));
            }
        }
    }

    public int XmlLanguageIndex
    {
        get
        {
            xmlLanguageIndexes ??= XmlLanguageOptions
                .Select(static (entry, index) => (entry, index))
                .ToDictionary(static item => item.entry, static item => item.index, StringComparer.OrdinalIgnoreCase);
            return xmlLanguageIndexes.GetValueOrDefault(XmlLanguage, 0);
        }

        set
        {
            if (value >= 0 && value < XmlLanguageOptions.Count)
            {
                XmlLanguage = XmlLanguageOptions[value];
            }
        }
    }

    public bool IsXmlLanguageEnabled => SaveFormat == ChapterExportFormat.Xml;

    public string UiLanguage
    {
        get;
        internal set => SetProperty(ref field, value);
    } = string.Empty;

    public IAppLocalizer Localizer { get; }

    public IExpressionAuthoringService ExpressionAuthoringService { get; }

    public bool AutoGenerateNames
    {
        get
        {
            return Workspace.OperationDrafts.AutoGenerateNames;
        }

        set
        {
            var previousTemplate = Workspace.OperationDrafts.UseTemplateNames;
            if (Workspace.OperationDrafts.SetAutoGenerateNames(value))
            {
                InvalidatePendingContentPreview();
                OnPropertyChanged();
                if (previousTemplate != Workspace.OperationDrafts.UseTemplateNames)
                {
                    OnPropertyChanged(nameof(UseTemplateNames));
                }

                OnPropertyChanged(nameof(ChapterNameModeIndex));
                OnPropertyChanged(nameof(IsTemplateFileApplicable));
                RefreshRows();
            }
        }
    }

    public bool UseTemplateNames
    {
        get
        {
            return Workspace.OperationDrafts.UseTemplateNames;
        }

        set
        {
            var previousAuto = Workspace.OperationDrafts.AutoGenerateNames;
            if (Workspace.OperationDrafts.SetUseTemplateNames(value))
            {
                InvalidatePendingContentPreview();
                OnPropertyChanged();
                if (previousAuto != Workspace.OperationDrafts.AutoGenerateNames)
                {
                    OnPropertyChanged(nameof(AutoGenerateNames));
                }

                OnPropertyChanged(nameof(ChapterNameModeIndex));
                OnPropertyChanged(nameof(IsTemplateFileApplicable));
                RefreshRows();
            }
        }
    }

    public string ChapterNameTemplateText
    {
        get
        {
            return Workspace.OperationDrafts.ChapterNameTemplateText;
        }

        set
        {
            if (Workspace.OperationDrafts.SetChapterNameTemplateText(value))
            {
                InvalidatePendingContentPreview();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ChapterNameModeIndex));
                RefreshRows();
            }
        }
    }

    public string ChapterNameTemplateStatus
    {
        get => chapterNameTemplateStatus;
        set => SetProperty(ref chapterNameTemplateStatus, value);
    }

    public int ChapterNameModeIndex
    {
        get
        {
            if (UseTemplateNames && !string.IsNullOrWhiteSpace(ChapterNameTemplateText))
            {
                return 2;
            }

            if (UseTemplateNames)
            {
                return 1;
            }

            return 0;
        }

        set
        {
            if (isRefreshingChapterNameModeOptions || value == ChapterNameModeIndex)
            {
                return;
            }

            AutoGenerateNames = false;
            UseTemplateNames = value is 1 or 2;
            if (value != 2)
            {
                ChapterNameTemplateText = string.Empty;
                ChapterNameTemplateStatus = Localizer.GetString("Status.TemplateNotSelected");
            }

            OnPropertyChanged();
        }
    }

    public int OrderShift
    {
        get
        {
            return Workspace.OperationDrafts.OrderShift;
        }

        set
        {
            if (Workspace.OperationDrafts.SetOrderShift(value))
            {
                InvalidatePendingContentPreview();
                OnPropertyChanged();
                RefreshRows();
                RefreshContentOptionsPreview();
            }
        }
    }

    public string Expression
    {
        get
        {
            return Workspace.OperationDrafts.Expression;
        }

        set
        {
            if (Workspace.OperationDrafts.SetExpression(value))
            {
                OnPropertyChanged();
                ScheduleExpressionPreview();
            }
        }
    }

    public string ExpressionPresetId
    {
        get
        {
            return Workspace.OperationDrafts.ExpressionPresetId;
        }

        set
        {
            if (Workspace.OperationDrafts.SetExpressionPresetId(value))
            {
                OnPropertyChanged();
            }
        }
    }

    public string ExpressionSourceName
    {
        get
        {
            return Workspace.OperationDrafts.ExpressionSourceName;
        }

        set
        {
            if (Workspace.OperationDrafts.SetExpressionSourceName(value))
            {
                OnPropertyChanged();
            }
        }
    }

    public string? SaveDirectory
    {
        get
        {
            return Workspace.ExportPreferences.SaveDirectory;
        }

        internal set
        {
            if (Workspace.ExportPreferences.SetSaveDirectory(value))
            {
                OnPropertyChanged();
                OnPropertyChanged(nameof(EffectiveSaveDirectoryDisplay));
                OnPropertyChanged(nameof(SaveButtonTooltip));
            }
        }
    }

    public string EffectiveSaveDirectoryDisplay
    {
        get
        {
            var directory = ResolveSaveDirectory(directoryOverride: null);
            return directory ?? string.Empty;
        }
    }

    public string StatusText
    {
        get => statusText;
        private set => SetProperty(ref statusText, value);
    }

    public IReadOnlyList<HistoryEntryViewModel> HistoryEntries
    {
        get => historyEntries;
        private set => SetProperty(ref historyEntries, value);
    }

    public bool HasHistory => HistoryEntries.Count > 0;

    public bool CanOpenHistory => Workspace.ContentSession is not null;

    public string HistoryLifetimeText => Localizer.GetString("History.SessionLifetimeShort");

    /// <summary>Gets whether ending this document session would discard history, a draft, or unexported content.</summary>
    public bool RequiresSessionLossConfirmation
    {
        get
        {
            var history = Workspace.ContentSession?.GetHistorySnapshot();
            var hasHistory = history is not null && history.Nodes.Length > 1;
            return hasHistory || pendingContentPreview is not null || HasUnexportedContent;
        }
    }

    public bool HasUnexportedContent
    {
        get
        {
            if (CurrentInfo is null)
            {
                return false;
            }

            var capture = Workspace.CaptureExportSnapshot(
                workspaceContentRows.GetCurrentChapterSet(),
                Workspace.CreateSerializationOptions(),
                Workspace.CurrentTrackIndex);
            return !Workspace.IsExported(capture);
        }
    }

    public Func<SessionReplacementRequest, CancellationToken, ValueTask<SessionReplacementResult>>? SessionReplacementConfirmation { get; set; }

    /// <summary>Asks the host before ending the current session.</summary>
    public ValueTask<SessionReplacementResult> ConfirmSessionReplacementAsync(
        SessionReplacementRequest request,
        CancellationToken cancellationToken) =>
        SessionReplacementConfirmation is null
            ? ValueTask.FromResult(new SessionReplacementResult(SessionReplacementAction.Continue))
            : SessionReplacementConfirmation(request, cancellationToken);

    private SessionReplacementRequest? CreateSessionReplacementRequest(ChapterSourceDocument source)
    {
        if (!RequiresSessionLossConfirmation)
        {
            return null;
        }

        var history = Workspace.ContentSession?.GetHistorySnapshot();
        return new SessionReplacementRequest(
            source.DisplayName,
            history is not null && history.Nodes.Length > 1,
            pendingContentPreview is not null,
            HasUnexportedContent);
    }

    /// <summary>Ends the current session and drops its host projections and drafts.</summary>
    public void EndDocumentSession()
    {
        expressionPreviewTimer.Stop();
        if (pendingContentPreview is { } preview)
        {
            CancelContentPreview(preview);
            pendingContentPreview = null;
        }
        ExpressionPreviewText = string.Empty;

        Workspace.ClearSession();
        SourcePath = string.Empty;
        Rows.Clear();
        ClipOptions.Clear();
        ClipDisplayOptions.Clear();
        SelectedClipIndex = -1;
        SelectedRowIndexes = [];
        HistoryEntries = [];
        historySnapshot = null;
        NotifyStateChanged();
    }

    public string UndoDescription => CurrentHistoryNode?.Description ?? string.Empty;

    public string RedoDescription => PreferredRedoNode?.Description ?? string.Empty;

    public bool CanUndo => historySnapshot is { } snapshot && snapshot.CursorId != snapshot.RootId;

    public bool CanRedo => PreferredRedoNode is not null;

    private SessionHistoryNodeSnapshot? CurrentHistoryNode
    {
        get
        {
            var snapshot = historySnapshot;
            return snapshot?.Nodes.FirstOrDefault(node => node.Id == snapshot.CursorId);
        }
    }

    private SessionHistoryNodeSnapshot? PreferredRedoNode
    {
        get
        {
            var snapshot = historySnapshot;
            var cursor = snapshot?.Nodes.FirstOrDefault(node => node.Id == snapshot.CursorId);
            var childId = cursor is null
                ? (Guid?)null
                : cursor.PreferredChildId ?? (cursor.ChildIds.IsEmpty ? null : cursor.ChildIds[0]);
            return childId is null
                ? null
                : snapshot?.Nodes.FirstOrDefault(node => node.Id == childId.Value);
        }
    }

    public double Progress
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(IsOperationRunning));
            }
        }
    }

    public bool IsOperationRunning => Progress is > 0 and < 1;

    public IReadOnlyList<ReferencedMediaFile> RelatedMediaReferences =>
        Workspace.ClipSession?.RelatedMedia ?? [];

    public bool CanAppendMpls => Workspace.ClipSession?.CanAppendMpls == true;

    public bool CanCombine => Workspace.ClipSession?.CanCombine == true && !IsChapterGridReadOnly;

    public bool CanOpenContentTools => CanEditRows;

    public bool CanSave => CurrentInfo is not null;

    public bool CanRefreshRows => CurrentInfo is not null;

    public bool CanEditRows => CurrentInfo is not null && !IsChapterGridReadOnly;

    public bool CanOpenRelatedMedia => Capabilities.CanOpenLocalPaths && RelatedMediaReferences.Count > 0;

    public bool CanUseClipboard => Capabilities.CanReadClipboard || Capabilities.CanWriteClipboard;

    public bool CanUseExternalTools => Capabilities.CanConfigureExternalTools;

    public bool CanRunExternalActions => Capabilities.CanRunExternalProcesses;

    public bool EmitBom
    {
        get
        {
            return Workspace.ExportPreferences.EmitBom;
        }

        internal set
        {
            if (Workspace.ExportPreferences.SetEmitBom(value))
            {
                OnPropertyChanged();
            }
        }
    }

    public OutputTextEncoding OutputTextEncoding
    {
        get
        {
            return Workspace.ExportPreferences.TextEncoding;
        }

        internal set
        {
            if (Workspace.ExportPreferences.SetTextEncoding(value))
            {
                OnPropertyChanged();
            }
        }
    }

    public UiCommand LoadCommand { get; private set; } = null!;

    public UiCommand ReloadCommand { get; private set; } = null!;

    public UiCommand AppendMplsCommand { get; private set; } = null!;

    public UiCommand DropPathLoadCommand { get; private set; } = null!;

    public UiCommand SaveCommand { get; private set; } = null!;

    public UiCommand RefreshCommand { get; private set; } = null!;

    public UiCommand ChangeFpsCommand { get; private set; } = null!;

    public UiCommand SelectClipCommand { get; private set; } = null!;

    public UiCommand CombineCommand { get; private set; } = null!;

    public UiCommand EditTimeCommand { get; private set; } = null!;

    public UiCommand EditNameCommand { get; private set; } = null!;

    public UiCommand EditFrameCommand { get; private set; } = null!;

    public UiCommand DeleteCommand { get; private set; } = null!;

    public UiCommand InsertCommand { get; private set; } = null!;

    public UiCommand PreviewCommand { get; private set; } = null!;

    public UiCommand LogCommand { get; private set; } = null!;

    public UiCommand SettingsCommand { get; private set; } = null!;

    public UiCommand LanguageCommand { get; private set; } = null!;

    public UiCommand ExpressionCommand { get; private set; } = null!;

    public UiCommand TemplateNamesCommand { get; private set; } = null!;

    public UiCommand ZonesCommand { get; private set; } = null!;

    public UiCommand ForwardShiftCommand { get; private set; } = null!;

    public UiCommand HistoryCommand { get; private set; } = null!;

    public UiCommand PreviewContentOptionsCommand { get; private set; } = null!;

    public UiCommand ApplyContentPreviewCommand { get; private set; } = null!;

    public UiCommand RefreshContentPreviewCommand { get; private set; } = null!;

    public UiCommand CancelContentPreviewCommand { get; private set; } = null!;

    public UiCommand UndoCommand { get; private set; } = null!;

    public UiCommand RedoCommand { get; private set; } = null!;

    public UiCommand NavigateHistoryCommand { get; private set; } = null!;

    public bool IsContentPreviewPending => pendingContentPreview is not null || expressionPreviewTimer.IsEnabled;

    public string ExpressionPreviewText
    {
        get => pendingContentPreview is { } preview && !Workspace.IsContentTokenCurrent(preview.BaseToken)
            ? Localizer.GetString("Expression.Preview.Stale")
            : expressionPreviewText;
        private set
        {
            SetProperty(ref expressionPreviewText, value);
            OnPropertyChanged(nameof(HasFrameRateReview));
            OnPropertyChanged(nameof(FrameRateReviewTooltip));
            OnPropertyChanged(nameof(ContentPreviewMetadataTooltip));
            OnPropertyChanged(nameof(IsChapterGridReadOnly));
            OnPropertyChanged(nameof(CanEditRows));
            OnPropertyChanged(nameof(CanOpenContentTools));
            OnPropertyChanged(nameof(CanCombine));
            UpdateInlinePreviewProjection();
            if (InsertCommand is not null)
            {
                InsertCommand.RaiseCanExecuteChanged();
                DeleteCommand.RaiseCanExecuteChanged();
                ChangeFpsCommand.RaiseCanExecuteChanged();
                CombineCommand.RaiseCanExecuteChanged();
                TemplateNamesCommand.RaiseCanExecuteChanged();
                ZonesCommand.RaiseCanExecuteChanged();
                ForwardShiftCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsChapterGridReadOnly => isApplyingContentPreview || CanApplyContentPreview;

    public bool IsInlineCandidateVisible => pendingContentPreview is { IsValid: true } preview
        && Workspace.IsContentTokenCurrent(preview.BaseToken)
        && ExpressionPreviewProjector.Build(preview).HasChanges;

    public string ContentPreviewMetadataTooltip
    {
        get
        {
            if (pendingContentPreview is not { IsValid: true } preview
                || !Workspace.IsContentTokenCurrent(preview.BaseToken))
            {
                return string.Empty;
            }

            var projection = ExpressionPreviewProjector.Build(preview);
            return string.Join(Environment.NewLine, projection.Properties
                .Where(static property => property.OwnerKind != ExpressionPropertyOwnerKind.Chapter)
                .Select(property =>
                {
                    var row = new ExpressionPropertyRowViewModel(property, Localizer);
                    return $"{row.OwnerLabel} · {row.OwnerName} · {row.PropertyLabel}: {row.BeforeValue} → {row.CandidateValue}";
                }));
        }
    }

    public bool CanPreviewContentOptions => pendingContentPreview is null
        && !expressionPreviewTimer.IsEnabled;

    public bool CanRefreshContentPreview => pendingContentPreview is { } preview
        && !Workspace.IsContentTokenCurrent(preview.BaseToken);

    public bool CanApplyContentPreview => pendingContentPreview is { IsValid: true, Differences.IsEmpty: false } preview
        && Workspace.IsContentTokenCurrent(preview.BaseToken);

    public UiCommand OpenRelatedMediaCommand { get; private set; } = null!;

    public void SetFrameOptions(int frameRateIndex, bool roundFrames)
    {
        var priorComputationRate = ComputationFrameRate;
        suppressFrameOptionsRefresh = true;
        try
        {
            RoundFrames = roundFrames;
            var entry = FrameRateOptionForComboIndex(frameRateIndex);
            if (entry is not null)
            {
                SelectedFrameRateOption = entry;
                SelectedFrameRateIndex = frameRateIndex;
            }
            else
            {
                SelectedFrameRateOption = CurrentInfo is null
                    ? frameRateService.Options[0]
                    : frameRateService.FindByRate(CurrentInfo.FrameRate);
                SelectedFrameRateIndex = ComboIndexFor(SelectedFrameRateOption);
            }
        }
        finally
        {
            suppressFrameOptionsRefresh = false;
        }

        if (CurrentInfo is not null)
        {
            if (priorComputationRate != ComputationFrameRate)
            {
                InvalidatePendingContentPreview();
            }

            OnPropertyChanged(nameof(ExpressionFrameRate));
            ApplyFrameInfo();
        }
    }

    private void OnFrameOptionsChangedFromBinding(bool invalidatePendingPreview = true)
    {
        if (suppressFrameOptionsRefresh || CurrentInfo is null)
        {
            return;
        }

        if (invalidatePendingPreview)
        {
            InvalidatePendingContentPreview();
            OnPropertyChanged(nameof(ExpressionFrameRate));
        }
        ApplyFrameInfo();
    }

    /// <summary>Assigns frame-rate selection without re-running ApplyFrameInfo (used during internal refresh).</summary>
    private void SetSelectedFrameRateIndexSilent(int index)
    {
        suppressFrameOptionsRefresh = true;
        try
        {
            SelectedFrameRateIndex = index;
            OnPropertyChanged(nameof(SelectedFrameRateIndex));
        }
        finally
        {
            suppressFrameOptionsRefresh = false;
        }
    }




    public string BuildPreview()
    {
        if (CurrentInfo is null)
        {
            return string.Empty;
        }

        var chapterSet = workspaceContentRows.GetCurrentChapterSet();
        var entries = Workspace.CreateSerializationOptions();

        // Use composition-injected export service (same path family as save), not ad-hoc construction.
        var result = exportService.Serialize(chapterSet, entries);
        if (!result.Success)
        {
            return string.Join(Environment.NewLine, result.Diagnostics.Select(static diagnostic => diagnostic.Message));
        }

        return result.Content;
    }

    public IApplicationLogService LogService { get; }

    public void UpdateSelectedRows(IReadOnlySet<int> indexes)
    {
        SelectedRowIndexes = [.. indexes.Where(index => index >= 0)];
        OnPropertyChanged(nameof(SelectedRowCount));
        OnPropertyChanged(nameof(SelectedRowCountDisplay));
        NotifyCommandStates();
    }

    public string CreateZonesText()
    {
        if (CurrentInfo is null)
        {
            return string.Empty;
        }

        var indexes = SelectedRowIndexes.Count == 0
            ? [.. Enumerable.Range(0, CurrentInfo.Chapters.Count)]
            : SelectedRowIndexes;
        var result = editingService.CreateZones(CurrentInfo, indexes, ComputationFrameRate);
        SetStatus(result.Diagnostics.Count == 0 ? "Status.ZonesGenerated" : null, diagnostic: result.Diagnostics.FirstOrDefault());
        var zoneCount = string.IsNullOrEmpty(result.Zones) ? 0 : result.Zones.Split('/').Length - 1;
        Log(LogLevel.Information,
            $"Create zones: selectedRows={indexes.Count}, chapters={CurrentInfo.Chapters.Count}, zones={zoneCount}",
            "Zones",
            ("selectedRows", indexes.Count), ("chapters", CurrentInfo.Chapters.Count), ("zones", zoneCount));
        LogDiagnostics("Create zones", result.Diagnostics);
        NotifyStateChanged();
        return result.Zones;
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        OnPropertyChanged(nameof(IsChapterGridEmpty));
        OnPropertyChanged(nameof(ChapterCount));
        OnPropertyChanged(nameof(ChapterCountDisplay));
        NotifyCommandStates();
    }

    internal void NotifyStateChanged()
    {
        RefreshHistoryEntries();
        OnPropertyChanged(nameof(ExpressionFrameRate));
        OnPropertyChanged(nameof(IsClipSelectionVisible));
        OnPropertyChanged(nameof(IsClipCombineChecked));
        OnPropertyChanged(nameof(ClipStructureActionText));
        OnPropertyChanged(nameof(RelatedMediaReferences));
        OnPropertyChanged(nameof(CanAppendMpls));
        OnPropertyChanged(nameof(CanCombine));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(Workspace.HasUnexportedChanges));
        OnPropertyChanged(nameof(HasUnexportedContent));
        OnPropertyChanged(nameof(CanRefreshRows));
        OnPropertyChanged(nameof(CanEditRows));
        OnPropertyChanged(nameof(CanOpenRelatedMedia));
        OnPropertyChanged(nameof(CanUseClipboard));
        OnPropertyChanged(nameof(CanUseExternalTools));
        OnPropertyChanged(nameof(CanRunExternalActions));
        OnPropertyChanged(nameof(EffectiveSaveDirectoryDisplay));
        OnPropertyChanged(nameof(SourceDisplayText));
        OnPropertyChanged(nameof(ChapterCountDisplay));
        OnPropertyChanged(nameof(SelectedRowCountDisplay));
        OnPropertyChanged(nameof(ChapterCount));
        OnPropertyChanged(nameof(SelectedRowCount));
        NotifyShortcutHintProperties();
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoDescription));
        OnPropertyChanged(nameof(RedoDescription));
        OnPropertyChanged(nameof(CanApplyContentPreview));
        OnPropertyChanged(nameof(CanRefreshContentPreview));
        OnPropertyChanged(nameof(HistoryLifetimeText));
        NotifyCommandStates();
    }

    private void RefreshHistoryEntries()
    {
        historySnapshot = Workspace.ContentSession?.GetHistorySnapshot();
        HistoryEntries = HistoryEntryViewModel.CreateTree(historySnapshot, new Dictionary<Guid, HistoryEntryViewModel>(),
            new HashSet<Guid>(), static node => node.Description).All;
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(CanOpenHistory));
        HistoryCommand?.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoDescription));
        OnPropertyChanged(nameof(RedoDescription));
        UndoCommand?.RaiseCanExecuteChanged();
        RedoCommand?.RaiseCanExecuteChanged();
        NavigateHistoryCommand?.RaiseCanExecuteChanged();
        ApplyContentPreviewCommand?.RaiseCanExecuteChanged();
        RefreshContentPreviewCommand?.RaiseCanExecuteChanged();
    }

    private void NotifyCommandStates()
    {
        ReloadCommand.RaiseCanExecuteChanged();
        AppendMplsCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
        RefreshCommand.RaiseCanExecuteChanged();
        ChangeFpsCommand.RaiseCanExecuteChanged();
        SelectClipCommand.RaiseCanExecuteChanged();
        CombineCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
        InsertCommand.RaiseCanExecuteChanged();
        OpenRelatedMediaCommand.RaiseCanExecuteChanged();
        PreviewCommand.RaiseCanExecuteChanged();
        LogCommand.RaiseCanExecuteChanged();
        SettingsCommand.RaiseCanExecuteChanged();
        LanguageCommand.RaiseCanExecuteChanged();
        ExpressionCommand.RaiseCanExecuteChanged();
        TemplateNamesCommand.RaiseCanExecuteChanged();
        ZonesCommand.RaiseCanExecuteChanged();
        ForwardShiftCommand.RaiseCanExecuteChanged();
        PreviewContentOptionsCommand.RaiseCanExecuteChanged();
        ApplyContentPreviewCommand.RaiseCanExecuteChanged();
        RefreshContentPreviewCommand.RaiseCanExecuteChanged();
        CancelContentPreviewCommand.RaiseCanExecuteChanged();
        UndoCommand.RaiseCanExecuteChanged();
        RedoCommand.RaiseCanExecuteChanged();
        NavigateHistoryCommand.RaiseCanExecuteChanged();
    }



    private UiCommand WindowCommand(string id, Func<bool>? canExecute = null) =>
        new(async (_, token) =>
        {
            var toolId = new ToolId(id);
            await AuxiliaryToolHost.OpenAsync(
                toolId,
                new AuxiliaryToolRequest(ToolSession, Localizer, Capabilities),
                token);
        }, _ =>
            Capabilities.SecondarySurfaceMode != RuntimeSecondarySurfaceMode.Unavailable
            && (canExecute?.Invoke() ?? true));

    private async ValueTask OpenRelatedMediaAsync(object? parameter, CancellationToken cancellationToken)
    {
        if (shellService is null || !Capabilities.CanOpenLocalPaths)
        {
            SetStatus("Status.ShellUnavailable");
            Log(LogLevel.Warning,
                "Open related media skipped: shell unavailable",
                "Open",
                ("reference", (parameter as ReferencedMediaFile)?.RelativePath ?? string.Empty));
            NotifyStateChanged();
            return;
        }

        var reference = parameter as ReferencedMediaFile ?? RelatedMediaReferences.FirstOrDefault();
        var target = ResolveRelatedMediaPath(reference);

        if (string.IsNullOrWhiteSpace(target) || !File.Exists(target))
        {
            SetStatus("Status.RelatedMediaNotFound");
            Log(LogLevel.Warning,
                $"Related media not found: reference='{reference?.RelativePath ?? string.Empty}', resolved='{target ?? string.Empty}'",
                "Open",
                ("status", StatusText),
                ("reference", reference?.RelativePath ?? string.Empty),
                ("resolved", target ?? string.Empty));
            NotifyStateChanged();
            return;
        }

        await shellService.OpenAsync(target, cancellationToken);
        SetStatus("Status.OpenedFile", ("fileName", Path.GetFileName(target)));
        Log(LogLevel.Information, $"Opened related media: path='{target}'", "Open",
            ("status", StatusText), ("path", target));
        NotifyStateChanged();
    }

    private string? ResolveRelatedMediaPath(ReferencedMediaFile? reference)
    {
        if (reference is null)
        {
            return null;
        }
        if (!string.IsNullOrWhiteSpace(reference.AbsolutePath))
        {
            return reference.AbsolutePath;
        }
        if (string.IsNullOrWhiteSpace(CurrentPath))
        {
            return reference.RelativePath;
        }
        var baseDirectory = Directory.Exists(CurrentPath) ? CurrentPath : Path.GetDirectoryName(CurrentPath);
        return baseDirectory is null ? reference.RelativePath : Path.GetFullPath(Path.Combine(baseDirectory, reference.RelativePath));
    }

    public static decimal NormalizeFrameAccuracyTolerance(decimal value)
    {
        if (value <= 0m)
        {
            return 0.15m;
        }

        var bounded = Math.Clamp(value, 0.01m, 0.30m);
        foreach (var recommended in FrameAccuracyToleranceRecommendedValues)
        {
            if (Math.Abs(bounded - recommended) <= 0.01m)
            {
                return recommended;
            }
        }

        return bounded;
    }

    private static readonly decimal[] FrameAccuracyToleranceRecommendedValues =
    [
        0.05m,
        0.10m,
        0.15m,
        0.20m,
        0.25m,
        0.30m
    ];

    private enum EditKind
    {
        Time,
        Name,
        Frame
    }

}
