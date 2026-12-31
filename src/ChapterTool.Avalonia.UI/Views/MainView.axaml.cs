using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views.Controls;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.Shortcuts;

namespace ChapterTool.Avalonia.UI.Views;

/// <summary>Provides the shared ChapterTool workflow surface.</summary>
public sealed partial class MainView : UserControl
{
    private const double MinSingleRowClipWidth = 176;
    private const double TopToolbarHysteresis = 16;

    private readonly MainWindowViewModel viewModel;
    private readonly ShortcutRouter shortcutRouter;
    private readonly Func<Control, IFilePickerService> filePickerServiceFactory;
    private readonly UiOperationBoundary uiOperationBoundary;
    private readonly IEmbeddedToolPresenter embeddedToolPresenter;
    private readonly InViewSettingsCloseConfirmationPort? settingsCloseConfirmation;
    private readonly bool useInViewSessionReplacement;
    private readonly Dictionary<CellEditKey, ActiveCellEditState> activeCellEdits = [];
    private IFilePickerService? filePickerService;
    private bool windowCommandRefreshPending;
    private bool commandStateSubscribed;
    private bool shortcutSettingsSubscribed;
    private bool presenterHadTool;
    private Control? secondarySurfaceOpener;
    private Control? pendingPointerModalOpener;
    private Control? sessionReplacementOpener;
    private TaskCompletionSource<SessionReplacementResult>? sessionReplacementCompletion;
    private SettingsCloseConfirmationRequestedEventArgs? settingsCloseConfirmationRequest;
    private bool? topToolbarNarrow;
    private bool topToolbarStacked;
    private bool? topToolbarClipVisible;
    private (int Columns, bool StackedActions)? advancedOptionsLayout;

    private readonly record struct CellEditKey(ChapterRowViewModel Row, string? Column);

    private sealed class ActiveCellEditState(ChapterRowViewModel row, string? column, string? text)
    {
        public ChapterRowViewModel Row { get; } = row;

        public string? Column { get; } = column;

        public string? OriginalRowText { get; } = text;

        public string? OriginalEditorText { get; set; } = text;

        public string? DraftText { get; set; } = text;

        public TextBox? Editor { get; set; }

        public EventHandler<TextChangedEventArgs>? TextChangedHandler { get; set; }
    }

    public MainView()
    {
        throw new InvalidOperationException("MainWindow must be created by the application composition root.");
    }

    public MainView(
        MainWindowViewModel viewModel,
        Func<Control, IFilePickerService> filePickerServiceFactory)
        : this(viewModel, filePickerServiceFactory, new NoContentEmbeddedToolPresenter())
    {
    }

    public MainView(
        MainWindowViewModel viewModel,
        Func<Control, IFilePickerService> filePickerServiceFactory,
        IEmbeddedToolPresenter embeddedToolPresenter,
        bool useInViewSessionReplacement = false,
        InViewSettingsCloseConfirmationPort? settingsCloseConfirmation = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(filePickerServiceFactory);
        ArgumentNullException.ThrowIfNull(embeddedToolPresenter);
        this.viewModel = viewModel;
        this.filePickerServiceFactory = filePickerServiceFactory;
        this.embeddedToolPresenter = embeddedToolPresenter;
        this.settingsCloseConfirmation = settingsCloseConfirmation;
        this.useInViewSessionReplacement = useInViewSessionReplacement;
        viewModel.SessionReplacementConfirmation = ConfirmSessionReplacementAsync;
        shortcutRouter = new ShortcutRouter(
            viewModel,
            load: () => new ValueTask(BrowseAndLoadAsync()),
            navigateClip: NavigateClipAsync);
        uiOperationBoundary = new UiOperationBoundary(viewModel.ReportUnexpectedUiException);

        // UI-only adapter commands: pickers and DataGrid selection. All other
        // commands bind to MainWindowViewModel so CanExecute has a single owner.
        BrowseAndLoadCommand = new UiCommand(async (_, _) => await BrowseAndLoadAsync());
        AppendMplsCommand = new UiCommand(async (_, _) => await AppendMplsAsync(), _ => viewModel.CanAppendMpls);
        LoadChapterNameTemplateCommand = new UiCommand(async (_, _) => await LoadChapterNameTemplateAsync());
        LoadLuaExpressionScriptCommand = new UiCommand(async (_, _) => await LoadLuaExpressionScriptAsync());
        InsertSelectedCommand = new UiCommand(async (_, _) => await InsertSelectedAsync(), _ => viewModel.InsertCommand.CanExecute(null));
        DeleteSelectedCommand = new UiCommand(async (_, _) => await DeleteSelectedAsync(), _ => viewModel.DeleteCommand.CanExecute(null));
        OpenZonesCommand = new UiCommand(async (_, _) => await OpenZonesAsync(), _ => viewModel.CanOpenContentTools);
        OpenForwardShiftCommand = new UiCommand(async (_, _) => await OpenForwardShiftAsync(), _ => viewModel.CanOpenContentTools);
        ApplyContentPreviewCommand = new UiCommand(async (_, _) => await PreserveGridStateAsync(() => viewModel.ApplyContentPreviewCommand.ExecuteAsync()), _ => viewModel.CanApplyContentPreview);
        CloseEmbeddedToolCommand = new UiCommand(
            async (_, cancellationToken) => await embeddedToolPresenter.CloseCurrentAsync(cancellationToken),
            _ => embeddedToolPresenter.ToolId is not null);

        viewModel.SetUiErrorHandler(viewModel.ReportUnexpectedUiException);
        foreach (var command in UiAdapterCommands())
        {
            command.ErrorHandler = viewModel.ReportUnexpectedUiException;
        }

        InitializeComponent();
        SessionReplacementContinueButton.Click += (_, _) => CompleteSessionReplacement(SessionReplacementAction.Continue);
        SessionReplacementCancelButton.Click += (_, _) => CompleteSessionReplacement(SessionReplacementAction.Cancel);
        SettingsCloseSaveButton.Click += (_, _) => CompleteSettingsCloseConfirmation(SettingsCloseAction.Save);
        SettingsCloseDiscardButton.Click += (_, _) => CompleteSettingsCloseConfirmation(SettingsCloseAction.Discard);
        SettingsCloseCancelButton.Click += (_, _) => CompleteSettingsCloseConfirmation(SettingsCloseAction.Cancel);
        if (settingsCloseConfirmation is not null)
        {
            settingsCloseConfirmation.ConfirmationRequested += OnSettingsCloseConfirmationRequested;
        }
        AddHandler(InputElement.KeyDownEvent, OnModalKeyDown, RoutingStrategies.Tunnel);
        AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        GotFocus += OnFocusChanged;
        DataContext = viewModel;
        ClipBox.PropertyChanged += OnClipSelectorPropertyChanged;
        ApplyTopToolbarLayout(Bounds.Width);
        SubscribeShortcutSettingsSaved();
        UpdateSecondarySurface();
        ApplyAdvancedOptionsLayout();
        RaiseCommandStates();
    }

    private void OnShortcutsSaved(Contracts.Shortcuts.ShortcutSettings settings)
    {
        viewModel.SetShortcutSettings(settings);
        shortcutRouter.UpdateMapping(viewModel.ActiveShortcutMapping);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        filePickerService ??= filePickerServiceFactory(this);
        SubscribeShortcutSettingsSaved();
        if (commandStateSubscribed)
        {
            return;
        }

        viewModel.Localizer.CultureChanged += OnSecondarySurfaceCultureChanged;
        embeddedToolPresenter.ContentChanged += OnSecondarySurfaceChanged;
        SubscribeViewModelCommandState();
        commandStateSubscribed = true;
        UpdateSecondarySurface();
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        ApplyTopToolbarLayout(e.NewSize.Width);
        ApplyAdvancedOptionsLayout();
    }

    private void OnClipSelectorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty)
        {
            ApplyTopToolbarLayout(Bounds.Width);
        }
    }

    private void ApplyTopToolbarLayout(double width)
    {
        var clipVisible = ClipBox.IsVisible;
        var stacked = width <= 560;
        var isNarrow = stacked || ShouldUseNarrowTopToolbar(width, clipVisible);
        if (topToolbarNarrow == isNarrow && topToolbarStacked == stacked && topToolbarClipVisible == clipVisible)
        {
            return;
        }

        topToolbarNarrow = isNarrow;
        topToolbarStacked = stacked;
        topToolbarClipVisible = clipVisible;
        TopToolbarActionsGroup.ColumnSpacing = stacked ? 0 : 6;
        TopToolbarGrid.Margin = default;
        if (isNarrow)
        {
            TopToolbarGrid.ColumnDefinitions = new ColumnDefinitions(stacked ? "Auto,*" : "Auto,*,Auto");
            TopToolbarGrid.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto,Auto" : "Auto,Auto");
            SetGridPosition(LoadSaveGroup, 0, 0);
            SetGridPosition(ClipBox, 0, 1);
            SetGridPosition(TopToolbarFrameRateGroup, stacked ? 2 : 0, stacked ? 0 : 2, stacked ? 2 : 1);
            SetGridPosition(TopToolbarActionsGroup, 1, 0, stacked ? 2 : 3);
            TopToolbarActionsGroup.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
            TopToolbarActionsGroup.HorizontalAlignment = HorizontalAlignment.Stretch;
            ActionsDivider.IsVisible = false;
            FrameRateDivider.IsVisible = false;
            ClipBox.MinWidth = 0;
            ClipBox.MaxWidth = 288;
            ClipBox.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            TopToolbarGrid.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto");
            TopToolbarGrid.RowDefinitions = new RowDefinitions("Auto");
            SetGridPosition(LoadSaveGroup, 0, 0);
            SetGridPosition(ClipBox, 0, 1);
            SetGridPosition(TopToolbarActionsGroup, 0, 2);
            SetGridPosition(TopToolbarFrameRateGroup, 0, 3);
            TopToolbarActionsGroup.ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto");
            TopToolbarActionsGroup.HorizontalAlignment = HorizontalAlignment.Right;
            ActionsDivider.IsVisible = true;
            FrameRateDivider.IsVisible = true;
            ClipBox.MinWidth = MinSingleRowClipWidth;
            ClipBox.MaxWidth = 288;
            ClipBox.HorizontalAlignment = HorizontalAlignment.Left;
        }
    }

    private bool ShouldUseNarrowTopToolbar(double width, bool clipVisible)
    {
        if (width <= 0)
        {
            return false;
        }

        var loadSaveWidth = LoadSaveGroup.DesiredSize.Width;
        var roundFramesWidth = RoundFramesBox.DesiredSize.Width;
        var actionButtonsWidth = TopToolbarActionButtons.DesiredSize.Width;
        if (loadSaveWidth <= 0 || roundFramesWidth <= 0 || actionButtonsWidth <= 0)
        {
            // Before the first measure pass completes, keep the single-row layout.
            return false;
        }

        var gridSpacing = TopToolbarGrid.ColumnSpacing;
        var horizontalMargin = TopToolbarGrid.Parent is Grid inner && inner.Parent is Grid outer
            ? outer.Margin.Left + outer.Margin.Right
            : 0;
        var actionsDividerWidth = ActionsDivider.Width + ActionsDivider.Margin.Left + ActionsDivider.Margin.Right;
        var frameRateDividerWidth = FrameRateDivider.Width + FrameRateDivider.Margin.Left + FrameRateDivider.Margin.Right;
        var frameRateWidth = FrameRateBox.Width > 0 ? FrameRateBox.Width : FrameRateBox.DesiredSize.Width;
        var changeFpsWidth = ChangeFpsButton.Width > 0 ? ChangeFpsButton.Width : ChangeFpsButton.DesiredSize.Width;
        var clipWidth = clipVisible ? MinSingleRowClipWidth : 0;

        var actionsGroupWidth =
            roundFramesWidth + RoundFramesBox.Margin.Left + RoundFramesBox.Margin.Right
            + actionsDividerWidth
            + actionButtonsWidth
            + (TopToolbarActionsGroup.ColumnSpacing * 2);

        var frameRateGroupWidth =
            frameRateDividerWidth
            + frameRateWidth
            + changeFpsWidth
            + (TopToolbarFrameRateGroup.ColumnSpacing * 2);

        var requiredSingleRowWidth =
            horizontalMargin
            + loadSaveWidth
            + clipWidth
            + actionsGroupWidth
            + frameRateGroupWidth
            + (gridSpacing * 3);

        var threshold = topToolbarNarrow == true
            ? requiredSingleRowWidth + TopToolbarHysteresis
            : requiredSingleRowWidth;
        return width < threshold;
    }

    internal static bool IsNarrowAdvancedOptions(double width) => width <= 860;

    internal static bool UseTwoColumnAdvancedOptions(double width) => width <= 1100;

    /// <summary>Gets whether this view currently observes the static shortcut save event.</summary>
    internal bool ShortcutSettingsSubscribed => shortcutSettingsSubscribed;

    public UiCommand BrowseAndLoadCommand { get; }

    public UiCommand AppendMplsCommand { get; }

    public UiCommand LoadChapterNameTemplateCommand { get; }

    public UiCommand LoadLuaExpressionScriptCommand { get; }

    public UiCommand InsertSelectedCommand { get; }

    public UiCommand DeleteSelectedCommand { get; }

    public UiCommand OpenZonesCommand { get; }

    public UiCommand OpenForwardShiftCommand { get; }

    public UiCommand ApplyContentPreviewCommand { get; }

    public UiCommand CloseEmbeddedToolCommand { get; }

    private async ValueTask PreserveGridStateAsync(Func<ValueTask> execute)
    {
        var selected = ChapterGrid.SelectedItems
            .OfType<ChapterRowViewModel>()
            .Select(static row => (row.TrackId, row.ChapterId))
            .ToArray();
        var lastVisible = -1;
        foreach (var row in ChapterGrid.GetVisualDescendants().OfType<DataGridRow>())
        {
            if (row.IsVisible && row.TranslatePoint(default, ChapterGrid) is { } point
                && point.Y >= 0 && point.Y + row.Bounds.Height <= ChapterGrid.Bounds.Height)
            {
                lastVisible = Math.Max(lastVisible, row.Index);
            }
        }

        await execute();

        Dispatcher.UIThread.Post(() =>
        {
            ChapterGrid.SelectedItems.Clear();
            foreach (var row in viewModel.Rows.Where(row => selected.Contains((row.TrackId, row.ChapterId))))
            {
                ChapterGrid.SelectedItems.Add(row);
            }

            if (selected.Length == 1)
            {
                ChapterGrid.SelectedItem = viewModel.Rows.FirstOrDefault(row =>
                    selected[0] == (row.TrackId, row.ChapterId));
            }

            if (lastVisible >= 0 && lastVisible < viewModel.Rows.Count)
            {
                ChapterGrid.ScrollIntoView(viewModel.Rows[lastVisible], null);
            }
        }, DispatcherPriority.Loaded);
    }

    private async Task LoadAsync()
    {
        var path = string.IsNullOrWhiteSpace(viewModel.SourcePath)
            ? viewModel.CurrentPath
            : viewModel.SourcePath;
        await viewModel.LoadCommand.ExecuteAsync(path);
    }

    private async Task BrowseAndLoadAsync()
    {
        var source = await FilePickerService.PickSourceDocumentAsync(CancellationToken.None);
        if (source is null)
        {
            return;
        }

        await viewModel.LoadCommand.ExecuteAsync(source);
    }

    private async Task AppendMplsAsync()
    {
        var source = await FilePickerService.PickMplsDocumentAsync(CancellationToken.None);
        if (source is null)
        {
            return;
        }

        await viewModel.AppendMplsCommand.ExecuteAsync(source);
    }

    private async Task LoadChapterNameTemplateAsync()
    {
        var document = await FilePickerService.PickChapterNameTemplateAsync(CancellationToken.None);
        if (document is null)
        {
            return;
        }

        await viewModel.LoadChapterNameTemplateAsync(document, CancellationToken.None);
    }

    private async Task LoadLuaExpressionScriptAsync()
    {
        var document = await FilePickerService.PickLuaExpressionScriptAsync(CancellationToken.None);
        if (document is null)
        {
            return;
        }

        await viewModel.ToolSession.Expression.LoadScriptAsync(document, CancellationToken.None);
    }

    private async Task OpenZonesAsync()
    {
        viewModel.UpdateSelectedRows(SelectedIndexes());
        await viewModel.ZonesCommand.ExecuteAsync();
    }

    private async Task OpenForwardShiftAsync()
    {
        viewModel.UpdateSelectedRows(SelectedIndexes());
        await viewModel.ForwardShiftCommand.ExecuteAsync();
    }

    public Task InitializeAsync(
        string? startupPath = null,
        ChapterToolSettings? loadedSettings = null) => uiOperationBoundary.RunAsync(async () =>
    {
        if (loadedSettings is null)
        {
            await viewModel.LoadSettingsAsync(CancellationToken.None);
        }
        else
        {
            viewModel.ApplyLoadedSettings(loadedSettings);
        }

        shortcutRouter.UpdateMapping(viewModel.ActiveShortcutMapping);
        if (!string.IsNullOrWhiteSpace(startupPath))
        {
            viewModel.SourcePath = startupPath;
            await LoadAsync();
        }
    });

    private async void OnChapterGridCellEditEnded(object? sender, DataGridCellEditEndedEventArgs args) =>
        await uiOperationBoundary.RunAsync(async () => await CommitCellEditAsync(args).AsTask());

    private void OnChapterGridCellEditEnding(object? sender, DataGridCellEditEndingEventArgs args)
    {
        if (args.Row.DataContext is not ChapterRowViewModel row
            || !activeCellEdits.TryGetValue(new CellEditKey(row, ColumnTagId(args.Column)), out var edit)
            || args.EditingElement is not TextBox editor)
        {
            return;
        }

        edit.DraftText = editor.Text;
    }

    private async void OnDrop(object? sender, DragEventArgs args)
    {
        if (embeddedToolPresenter.IsModal)
        {
            args.Handled = true;
            return;
        }

        await uiOperationBoundary.RunAsync(async () =>
        {
            var source = await FilePickerService.ConvertDropAsync(args.DataTransfer, CancellationToken.None);
            if (source is null)
            {
                return;
            }

            await viewModel.DropPathLoadCommand.ExecuteAsync(source);
        });
    }

    private IFilePickerService FilePickerService =>
        filePickerService ?? throw new InvalidOperationException("The shared main view must be attached before file actions can run.");

    private async ValueTask<SessionReplacementResult> ConfirmSessionReplacementAsync(
        SessionReplacementRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (useInViewSessionReplacement)
        {
            return await ConfirmSessionReplacementInViewAsync(cancellationToken);
        }

        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return new SessionReplacementResult(SessionReplacementAction.Cancel);
        }

        var dialog = new ConfirmationDialog(new ConfirmationDialogOptions(
            Title: viewModel.Localizer.GetString("SessionLoss.Title"),
            Message: viewModel.Localizer.GetString("SessionLoss.Message"),
            PrimaryText: viewModel.Localizer.GetString("SessionLoss.Continue"),
            CancelText: viewModel.Localizer.GetString("Common.Cancel")));
        var choice = await dialog.ShowDialog<ConfirmationDialogChoice>(owner);
        cancellationToken.ThrowIfCancellationRequested();
        return choice == ConfirmationDialogChoice.Primary
            ? new SessionReplacementResult(SessionReplacementAction.Continue)
            : new SessionReplacementResult(SessionReplacementAction.Cancel);
    }

    private async ValueTask<SessionReplacementResult> ConfirmSessionReplacementInViewAsync(
        CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<SessionReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        sessionReplacementCompletion = completion;
        sessionReplacementOpener = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
        SessionReplacementOverlay.IsVisible = true;
        StatusBar.IsHitTestVisible = false;
        Dispatcher.UIThread.Post(() => SessionReplacementContinueButton.Focus(), DispatcherPriority.Input);
        using var registration = cancellationToken.Register(
            () => completion.TrySetCanceled(cancellationToken));
        try
        {
            return await completion.Task;
        }
        finally
        {
            SessionReplacementOverlay.IsVisible = false;
            StatusBar.IsHitTestVisible = !embeddedToolPresenter.IsModal;
            sessionReplacementCompletion = null;
            var opener = sessionReplacementOpener;
            sessionReplacementOpener = null;
            if (opener is not null)
            {
                Dispatcher.UIThread.Post(() => opener.Focus(), DispatcherPriority.Input);
            }
        }
    }

    private void CompleteSessionReplacement(SessionReplacementAction action) =>
        sessionReplacementCompletion?.TrySetResult(new SessionReplacementResult(action));

    private void OnSettingsCloseConfirmationRequested(object? sender, SettingsCloseConfirmationRequestedEventArgs args)
    {
        settingsCloseConfirmationRequest = args;
        SettingsCloseConfirmationOverlay.IsVisible = true;
        StatusBar.IsHitTestVisible = false;
        Dispatcher.UIThread.Post(() => SettingsCloseSaveButton.Focus(), DispatcherPriority.Input);
    }

    private void CompleteSettingsCloseConfirmation(SettingsCloseAction action)
    {
        var request = settingsCloseConfirmationRequest;
        settingsCloseConfirmationRequest = null;
        SettingsCloseConfirmationOverlay.IsVisible = false;
        StatusBar.IsHitTestVisible = !embeddedToolPresenter.IsModal;
        request?.Complete(action);
    }

    private async void OnKeyDown(object? sender, KeyEventArgs args) => await uiOperationBoundary.RunAsync(async () =>
    {
        if (TryHandleMacTextBoxUndoRedo(args))
        {
            return;
        }

        if (embeddedToolPresenter.IsModal)
        {
            if (IsTextInputKeyScope(args.Source as Visual))
            {
                if (Gesture(args) is { } inputGesture && !IsTextUndoGesture(inputGesture))
                {
                    args.Handled = true;
                }

                return;
            }

            if (Gesture(args) is not null || args.Key is Key.Insert or Key.Delete)
            {
                args.Handled = true;
            }

            return;
        }

        if (IsTextInputKeyScope(args.Source as Visual))
        {
            return;
        }

        if (await TryHandleEditKeyAsync(args))
        {
            return;
        }

        var gesture = Gesture(args);
        if (gesture is null)
        {
            return;
        }

        args.Handled = true;
        if (viewModel.ActiveShortcutMapping.ActionForGesture(gesture) is ShortcutCatalog.UndoId or ShortcutCatalog.RedoId)
        {
            await PreserveGridStateAsync(() => shortcutRouter.RouteAsync(gesture));
            return;
        }

        await shortcutRouter.RouteAsync(gesture);
    });

    private async void OnModalKeyDown(object? sender, KeyEventArgs args)
    {
        pendingPointerModalOpener = null;
        if (embeddedToolPresenter.ToolId is null && settingsCloseConfirmationRequest is null
            && sessionReplacementCompletion is null && args.Key is Key.PageUp or Key.PageDown
            && !IsTextInputKeyScope(args.Source as Visual) && Gesture(args) is { } clipGesture)
        {
            args.Handled = true;
            await uiOperationBoundary.RunAsync(async () => await shortcutRouter.RouteAsync(clipGesture));
            return;
        }

        if (settingsCloseConfirmationRequest is not null)
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                CompleteSettingsCloseConfirmation(SettingsCloseAction.Cancel);
                return;
            }

            if (args.Key == Key.Tab)
            {
                args.Handled = true;
                var controls = new[] { SettingsCloseSaveButton, SettingsCloseDiscardButton, SettingsCloseCancelButton };
                var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
                var index = Array.FindIndex(controls, control => ReferenceEquals(control, focused));
                var offset = args.KeyModifiers.HasFlag(KeyModifiers.Shift) ? controls.Length - 1 : 1;
                controls[index < 0 ? 0 : (index + offset) % controls.Length].Focus();
                return;
            }

            if (Gesture(args) is not null || args.Key is Key.Insert or Key.Delete)
            {
                args.Handled = true;
            }

            return;
        }

        if (sessionReplacementCompletion is not null)
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                CompleteSessionReplacement(SessionReplacementAction.Cancel);
                return;
            }

            if (args.Key == Key.Tab)
            {
                args.Handled = true;
                var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
                (ReferenceEquals(focused, SessionReplacementContinueButton)
                    ? SessionReplacementCancelButton
                    : SessionReplacementContinueButton).Focus();
                return;
            }

            if (Gesture(args) is not null || args.Key is Key.Insert or Key.Delete)
            {
                args.Handled = true;
            }

            return;
        }

        if (embeddedToolPresenter.ToolId is null)
        {
            return;
        }

        if (args.Key == Key.Escape)
        {
            args.Handled = true;
            await uiOperationBoundary.RunAsync(async () => await CloseEmbeddedToolCommand.ExecuteAsync());
            return;
        }

        if (!embeddedToolPresenter.IsModal || args.Key != Key.Tab)
        {
            return;
        }

        args.Handled = true;
        FocusNextModalControl(args.KeyModifiers.HasFlag(KeyModifiers.Shift));
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (embeddedToolPresenter.ToolId is not null || args.Source is not Visual source)
        {
            return;
        }

        pendingPointerModalOpener = (source as Control ?? source.FindAncestorOfType<Control>()) is { } control
            && control.Focusable
            && control.IsTabStop
            && control.IsEffectivelyVisible
            && control.IsEffectivelyEnabled
                ? control
                : source.GetVisualAncestors()
                    .OfType<Control>()
                    .FirstOrDefault(static ancestor => ancestor.Focusable
                        && ancestor.IsTabStop
                        && ancestor.IsEffectivelyVisible
                        && ancestor.IsEffectivelyEnabled);
    }

    private static bool IsTextUndoGesture(string gesture) =>
        gesture is "Ctrl+Z" or "Ctrl+Y" or "Ctrl+Shift+Z" or "Meta+Z" or "Meta+Shift+Z";

    private bool TryHandleMacTextBoxUndoRedo(KeyEventArgs args)
    {
        if (args.Key != Key.Z
            || !args.KeyModifiers.HasFlag(KeyModifiers.Meta)
            || args.KeyModifiers.HasFlag(KeyModifiers.Control)
            || args.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return false;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        var textBox = focused as TextBox ?? focused?.FindAncestorOfType<TextBox>();
        if (textBox is null)
        {
            return false;
        }

        if (args.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            textBox.Redo();
        }
        else
        {
            textBox.Undo();
        }

        args.Handled = true;
        return true;
    }

    private void OnFocusChanged(object? sender, RoutedEventArgs args)
    {
        if (settingsCloseConfirmationRequest is not null
            && !IsInsideSettingsCloseConfirmationOverlay(args.Source as Visual))
        {
            SettingsCloseSaveButton.Focus();
            return;
        }

        if (sessionReplacementCompletion is not null && !IsInsideSessionReplacementOverlay(args.Source as Visual))
        {
            SessionReplacementContinueButton.Focus();
            return;
        }

        if (embeddedToolPresenter.IsModal)
        {
            if (!IsInsideModal(args.Source as Visual))
            {
                FocusFirstModalControl();
            }
        }
    }

    private bool IsInsideSessionReplacementOverlay(Visual? visual) =>
        visual is not null
        && (ReferenceEquals(visual, SessionReplacementOverlay)
            || visual.GetVisualAncestors().Any(ancestor => ReferenceEquals(ancestor, SessionReplacementOverlay)));

    private bool IsInsideSettingsCloseConfirmationOverlay(Visual? visual) =>
        visual is not null
        && (ReferenceEquals(visual, SettingsCloseConfirmationOverlay)
            || visual.GetVisualAncestors().Any(ancestor => ReferenceEquals(ancestor, SettingsCloseConfirmationOverlay)));

    private bool IsInsideModal(Visual? visual)
    {
        if (visual is null)
        {
            return false;
        }

        if (IsWithin(visual, SecondarySurfaceFrame))
        {
            return true;
        }

        var logicalAncestors = (visual as ILogical)?.GetLogicalAncestors().ToArray() ?? [];
        if (logicalAncestors.OfType<Popup>().Any(popup =>
            popup.PlacementTarget is Visual placementTarget && IsWithin(placementTarget, SecondarySurfaceFrame)))
        {
            return true;
        }

        if (logicalAncestors.OfType<ComboBox>().Any(comboBox =>
            IsWithin(comboBox, SecondarySurfaceFrame)))
        {
            return true;
        }

        var popup = visual.GetVisualAncestors().OfType<Popup>().FirstOrDefault();
        if (popup?.PlacementTarget is Visual placementTarget
            && IsWithin(placementTarget, SecondarySurfaceFrame))
        {
            return true;
        }

        return SecondarySurfaceFrame.GetVisualDescendants().OfType<ComboBox>()
            .Where(comboBox => comboBox.IsDropDownOpen)
            .SelectMany(comboBox => Enumerable.Range(0, comboBox.Items.Count)
                .Select(comboBox.ContainerFromIndex)
                .OfType<Visual>())
            .Any(container => IsWithin(visual, container));
    }

    private static bool IsWithin(Visual visual, Visual ancestor) =>
        ReferenceEquals(visual, ancestor)
        || visual.GetVisualAncestors().Any(candidate => ReferenceEquals(candidate, ancestor));

    private void FocusFirstModalControl()
    {
        var first = ModalTabStops().FirstOrDefault();
        first?.Focus();
    }

    private void FocusNextModalControl(bool backwards)
    {
        var controls = ModalTabStops().ToArray();
        if (controls.Length == 0)
        {
            return;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        var index = Array.FindIndex(controls, control => ReferenceEquals(control, focused));
        var next = index < 0
            ? (backwards ? controls.Length - 1 : 0)
            : (index + (backwards ? controls.Length - 1 : 1)) % controls.Length;
        controls[next].Focus();
    }

    private IEnumerable<Control> ModalTabStops() =>
        SecondarySurfaceFrame.GetVisualDescendants()
            .OfType<Control>()
            .Where(static control => control.IsTabStop && control.Focusable && control.IsEffectivelyVisible && control.IsEffectivelyEnabled);

    private async Task<bool> TryHandleEditKeyAsync(KeyEventArgs args)
    {
        switch (args.Key)
        {
            case Key.Insert:
                args.Handled = true;
                await viewModel.InsertCommand.ExecuteAsync(SelectedRowIndex());
                return true;
            case Key.Delete:
                args.Handled = true;
                await viewModel.DeleteCommand.ExecuteAsync(SelectedIndexes());
                return true;
            default:
                return false;
        }
    }

    private async ValueTask NavigateClipAsync(string gesture)
    {
        var next = gesture == "PageUp" ? viewModel.SelectedClipIndex - 1 : viewModel.SelectedClipIndex + 1;
        if (viewModel.SelectClipCommand.CanExecute(next))
        {
            await viewModel.SelectClipCommand.ExecuteAsync(next);
        }
    }

    private bool IsTextInputKeyScope(Visual? source)
    {
        if (IsTextInputVisual(source))
        {
            return true;
        }

        return TopLevel.GetTopLevel(this)?.FocusManager.GetFocusedElement() is Visual focused
            && IsTextInputVisual(focused);
    }

    private static bool IsTextInputVisual(Visual? source)
    {
        return source is TextBox or NumericUpDown or TextEditor or ExpressionEditor
            || source?.FindAncestorOfType<TextBox>() is not null
            || source?.FindAncestorOfType<NumericUpDown>() is not null
            || source?.FindAncestorOfType<TextEditor>() is not null
            || source?.FindAncestorOfType<ExpressionEditor>() is not null;
    }

    private string? Gesture(KeyEventArgs args)
    {
        var gesture = args.Key switch
        {
            Key.PageUp when args.KeyModifiers == KeyModifiers.None => "PageUp",
            Key.PageDown when args.KeyModifiers == KeyModifiers.None => "PageDown",
            _ => new KeyGesture(args.Key, args.KeyModifiers).ToString()
                .Replace("Command+", "Meta+", StringComparison.Ordinal)
                .Replace("Cmd+", "Meta+", StringComparison.Ordinal)
        };
        return viewModel.ActiveShortcutMapping.ContainsGesture(gesture) ? gesture : null;
    }

    private async ValueTask CommitCellEditAsync(DataGridCellEditEndedEventArgs args)
    {
        if (args.Row.DataContext is not ChapterRowViewModel row)
        {
            return;
        }

        var key = new CellEditKey(row, ColumnTagId(args.Column));
        activeCellEdits.Remove(key, out var initial);
        if (initial?.Editor is { } editor)
        {
            if (!string.IsNullOrEmpty(editor.Text) || string.IsNullOrEmpty(initial.DraftText))
            {
                initial.DraftText = editor.Text;
            }
        }

        DetachCellEditEditor(initial);
        if (args.EditAction != DataGridEditAction.Commit)
        {
            if (initial is not null)
            {
                RestoreCellText(initial);
            }

            return;
        }

        if (initial is not null && ReferenceEquals(initial.Row, args.Row.DataContext)
            && initial.Column == ColumnTagId(args.Column)
            && initial.OriginalEditorText == initial.DraftText)
        {
            RestoreCellText(initial);
            return;
        }

        var edit = CreateCellEdit(args, initial?.DraftText);
        if (edit is not null)
        {
            await edit();
        }
    }

    private void OnChapterGridBeginningEdit(object? sender, DataGridBeginningEditEventArgs args)
    {
        if (args.Row.DataContext is not ChapterRowViewModel row)
        {
            return;
        }

        var column = ColumnTagId(args.Column);
        var key = new CellEditKey(row, column);
        if (activeCellEdits.Remove(key, out var previous))
        {
            DetachCellEditEditor(previous);
        }

        activeCellEdits[key] = new ActiveCellEditState(row, column, CellText(row, column));
    }

    private void OnChapterGridPreparingCellForEdit(object? sender, DataGridPreparingCellForEditEventArgs args)
    {
        if (args.Row.DataContext is not ChapterRowViewModel row
            || !activeCellEdits.TryGetValue(new CellEditKey(row, ColumnTagId(args.Column)), out var edit)
            || args.EditingElement is not TextBox editor)
        {
            return;
        }

        DetachCellEditEditor(edit);
        edit.Editor = editor;
        edit.OriginalEditorText = editor.Text;
        edit.DraftText = editor.Text;
        edit.TextChangedHandler = (_, _) => edit.DraftText = editor.Text;
        editor.TextChanged += edit.TextChangedHandler;
    }

    private static void DetachCellEditEditor(ActiveCellEditState? edit)
    {
        if (edit?.Editor is not { } editor || edit.TextChangedHandler is not { } handler)
        {
            return;
        }

        editor.TextChanged -= handler;
        edit.Editor = null;
        edit.TextChangedHandler = null;
    }

    private static string? CellText(ChapterRowViewModel row, string? column) => column switch
    {
        ChapterGridColumnIds.Time => row.TimeText,
        ChapterGridColumnIds.Name => row.Name,
        ChapterGridColumnIds.Frames => row.FramesInfo,
        _ => null
    };

    private static void RestoreCellText(ActiveCellEditState edit)
    {
        var original = edit.OriginalRowText ?? string.Empty;
        switch (edit.Column)
        {
            case ChapterGridColumnIds.Time:
                edit.Row.TimeText = original;
                break;
            case ChapterGridColumnIds.Name:
                edit.Row.Name = original;
                break;
            case ChapterGridColumnIds.Frames:
                edit.Row.FramesInfo = original;
                break;
        }
    }

    private Func<ValueTask>? CreateCellEdit(DataGridCellEditEndedEventArgs args, string? draftText = null)
    {
        var row = GetCommittedRow(args);
        if (row is null)
        {
            return null;
        }

        var index = viewModel.Rows.IndexOf(row);
        if (index < 0)
        {
            return null;
        }

        return CreateCellEditAction(index, row, ColumnTagId(args.Column), draftText);
    }

    private static ChapterRowViewModel? GetCommittedRow(DataGridCellEditEndedEventArgs args) =>
        args.EditAction == DataGridEditAction.Commit ? args.Row.DataContext as ChapterRowViewModel : null;

    private static string? ColumnTagId(DataGridColumn column) =>
        column.Tag as string ?? column.Tag?.ToString();

    private Func<ValueTask>? CreateCellEditAction(int index, ChapterRowViewModel row, string? columnId, string? draftText = null) => columnId switch
    {
        ChapterGridColumnIds.Time => () => viewModel.EditTimeCommand.ExecuteAsync(new ChapterCellEdit(index, draftText ?? row.TimeText)),
        ChapterGridColumnIds.Name => () => viewModel.EditNameCommand.ExecuteAsync(new ChapterCellEdit(index, draftText ?? row.Name)),
        ChapterGridColumnIds.Frames => () => viewModel.EditFrameCommand.ExecuteAsync(new ChapterCellEdit(index, draftText ?? row.FramesInfo)),
        _ => null
    };

    private async ValueTask InsertSelectedAsync()
    {
        await viewModel.InsertCommand.ExecuteAsync(SelectedRowIndex());
    }

    private async ValueTask DeleteSelectedAsync()
    {
        await viewModel.DeleteCommand.ExecuteAsync(SelectedIndexes());
    }

    private int SelectedRowIndex() =>
        ChapterGrid.SelectedItem is ChapterRowViewModel row ? viewModel.Rows.IndexOf(row) : viewModel.Rows.Count;

    private HashSet<int> SelectedIndexes() =>
    [
        .. ChapterGrid.SelectedItems
            .OfType<ChapterRowViewModel>()
            .Select(row => viewModel.Rows.IndexOf(row))
            .Where(static index => index >= 0)
    ];

    private void OnOrderShiftValueChanged(object? sender, NumericUpDownValueChangedEventArgs args)
    {
        // Keep NumericUpDown non-null; binding remains authoritative for OrderShift.
        OrderShiftBox.Value ??= 0;
    }

    private void SubscribeViewModelCommandState()
    {
        foreach (var command in ViewModelCommandsForAdapterRefresh())
        {
            command.CanExecuteChanged += ScheduleWindowCommandRefresh;
        }

        viewModel.Rows.CollectionChanged += ScheduleWindowCommandRefresh;
    }

    private void UnsubscribeViewModelCommandState()
    {
        foreach (var command in ViewModelCommandsForAdapterRefresh())
        {
            command.CanExecuteChanged -= ScheduleWindowCommandRefresh;
        }

        viewModel.Rows.CollectionChanged -= ScheduleWindowCommandRefresh;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UnsubscribeShortcutSettingsSaved();
        if (commandStateSubscribed)
        {
            UnsubscribeViewModelCommandState();
            embeddedToolPresenter.ContentChanged -= OnSecondarySurfaceChanged;
            viewModel.Localizer.CultureChanged -= OnSecondarySurfaceCultureChanged;
            commandStateSubscribed = false;
        }

        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Subscribes to the process-wide shortcut save event. The event is static and the
    /// composition root keeps one view instance, so a detached view must subscribe again.
    /// </summary>
    private void SubscribeShortcutSettingsSaved()
    {
        if (shortcutSettingsSubscribed)
        {
            return;
        }

        SettingsToolViewModel.ShortcutsSaved += OnShortcutsSaved;
        shortcutSettingsSubscribed = true;
    }

    private void UnsubscribeShortcutSettingsSaved()
    {
        if (!shortcutSettingsSubscribed)
        {
            return;
        }

        SettingsToolViewModel.ShortcutsSaved -= OnShortcutsSaved;
        shortcutSettingsSubscribed = false;
    }

    private void OnSecondarySurfaceChanged(object? sender, EventArgs args) => UpdateSecondarySurface();

    private void OnSecondarySurfaceCultureChanged(object? sender, EventArgs args)
    {
        UpdateSecondarySurfaceTitle();
        Dispatcher.UIThread.Post(() => ApplyTopToolbarLayout(Bounds.Width), DispatcherPriority.Loaded);
    }

    private void UpdateSecondarySurface()
    {
        var hadTool = presenterHadTool;
        var hasTool = embeddedToolPresenter.ToolId is not null;
        var isModal = embeddedToolPresenter.IsModal;
        if (!hadTool && hasTool)
        {
            secondarySurfaceOpener = pendingPointerModalOpener
                ?? TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
            pendingPointerModalOpener = null;
        }

        SecondarySurface.Content = embeddedToolPresenter.Content;
        SecondarySurfaceFrame.IsVisible = embeddedToolPresenter.Content is not null;
        SecondarySurface.IsVisible = embeddedToolPresenter.Content is not null;
        StatusBar.IsHitTestVisible = !isModal;
        CloseEmbeddedToolCommand.RaiseCanExecuteChanged();
        UpdateSecondarySurfaceTitle();
        presenterHadTool = hasTool;

        if (isModal)
        {
            Dispatcher.UIThread.Post(FocusFirstModalControl, DispatcherPriority.Input);
        }
        else if (!hadTool && hasTool)
        {
            Dispatcher.UIThread.Post(() => SecondarySurfaceCloseButton.Focus(), DispatcherPriority.Input);
        }
        else if (hadTool && !hasTool)
        {
            var opener = secondarySurfaceOpener;
            secondarySurfaceOpener = null;
            if (opener is not null)
            {
                Dispatcher.UIThread.Post(() => opener.Focus(), DispatcherPriority.Input);
            }
        }
    }

    private void UpdateSecondarySurfaceTitle()
    {
        SecondarySurfaceTitle.Text = embeddedToolPresenter.TitleResourceKey is { } key
            ? viewModel.Localizer.GetString(key)
            : string.Empty;
        AutomationProperties.SetName(SecondarySurfaceTitle, SecondarySurfaceTitle.Text);
    }

    private IEnumerable<UiCommand> ViewModelCommandsForAdapterRefresh()
    {
        yield return viewModel.AppendMplsCommand;
        yield return viewModel.SaveCommand;
        yield return viewModel.InsertCommand;
        yield return viewModel.DeleteCommand;
        yield return viewModel.ApplyContentPreviewCommand;
        yield return viewModel.ZonesCommand;
        yield return viewModel.ForwardShiftCommand;
    }

    private IEnumerable<UiCommand> UiAdapterCommands()
    {
        yield return BrowseAndLoadCommand;
        yield return AppendMplsCommand;
        yield return LoadChapterNameTemplateCommand;
        yield return LoadLuaExpressionScriptCommand;
        yield return InsertSelectedCommand;
        yield return DeleteSelectedCommand;
        yield return OpenZonesCommand;
        yield return OpenForwardShiftCommand;
        yield return ApplyContentPreviewCommand;
        yield return CloseEmbeddedToolCommand;
    }

    private void RaiseCommandStates()
    {
        AppendMplsCommand.RaiseCanExecuteChanged();
        InsertSelectedCommand.RaiseCanExecuteChanged();
        DeleteSelectedCommand.RaiseCanExecuteChanged();
        OpenZonesCommand.RaiseCanExecuteChanged();
        OpenForwardShiftCommand.RaiseCanExecuteChanged();
        ApplyContentPreviewCommand.RaiseCanExecuteChanged();
    }

    private void ScheduleWindowCommandRefresh(object? sender, EventArgs e)
    {
        if (windowCommandRefreshPending)
        {
            return;
        }

        windowCommandRefreshPending = true;
        Dispatcher.UIThread.Post(ExecuteWindowCommandRefresh);
    }

    private void ExecuteWindowCommandRefresh()
    {
        windowCommandRefreshPending = false;
        RaiseCommandStates();
    }

    private void ApplyAdvancedOptionsLayout()
    {
        var layoutWidth = Bounds.Width > 0 ? Bounds.Width : Width;
        var layoutHeight = Bounds.Height > 0 ? Bounds.Height : Height;
        AdvancedOptionsScroll.MaxHeight = layoutHeight > 0
            ? Math.Max(128, layoutHeight * 0.45)
            : double.PositiveInfinity;
        var columns = layoutWidth <= 560 ? 1 : layoutWidth < 900 ? 2 : 4;
        var stackedActions = layoutWidth <= 640;
        viewModel.SetNarrowPreviewLayout(IsNarrowAdvancedOptions(layoutWidth));

        if (advancedOptionsLayout == (columns, stackedActions))
        {
            return;
        }

        advancedOptionsLayout = (columns, stackedActions);
        SetOptionLabelSharedGroup(XmlLanguageOptionsGroup, "LeftOptionLabel");
        SetOptionLabelSharedGroup(ChapterNameOptionsGroup, "LeftOptionLabel");
        SetOptionLabelSharedGroup(OrderShiftOptionsGroup, "LeftOptionLabel");
        if (stackedActions)
        {
            ExpressionOptionsGroup.RowDefinitions = new RowDefinitions("Auto,Auto");
            SetGridPosition(ExpressionActions, 1, 0, 3);
        }
        else
        {
            ExpressionOptionsGroup.RowDefinitions = new RowDefinitions("Auto");
            SetGridPosition(ExpressionActions, 0, 2);
        }

        if (columns == 1)
        {
            AdvancedOptionsGrid.ColumnDefinitions = new ColumnDefinitions("*");
            AdvancedOptionsGrid.RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto");

            SetGridPosition(FormatOptionsGroup, 0, 0);
            SetGridPosition(ChapterNameOptionsGroup, 1, 0);
            SetGridPosition(XmlLanguageOptionsGroup, 2, 0);
            SetGridPosition(OrderShiftOptionsGroup, 3, 0);
            SetGridPosition(ExpressionOptionsGroup, 4, 0);
            return;
        }

        if (columns == 2)
        {
            AdvancedOptionsGrid.ColumnDefinitions = new ColumnDefinitions("*,*");
            AdvancedOptionsGrid.RowDefinitions = new RowDefinitions("Auto,Auto,Auto");

            SetGridPosition(FormatOptionsGroup, 0, 0);
            SetGridPosition(ChapterNameOptionsGroup, 0, 1);
            SetGridPosition(XmlLanguageOptionsGroup, 1, 0);
            SetGridPosition(OrderShiftOptionsGroup, 1, 1);
            SetGridPosition(ExpressionOptionsGroup, 2, 0, 2);
            return;
        }

        AdvancedOptionsGrid.ColumnDefinitions = new ColumnDefinitions("*,*,1.15*,*");
        AdvancedOptionsGrid.RowDefinitions = new RowDefinitions("Auto,Auto");

        SetGridPosition(FormatOptionsGroup, 0, 0);
        SetGridPosition(XmlLanguageOptionsGroup, 0, 1);
        SetGridPosition(ChapterNameOptionsGroup, 0, 2);
        SetGridPosition(OrderShiftOptionsGroup, 0, 3);
        SetGridPosition(ExpressionOptionsGroup, 1, 0, 4);
    }

    private static void SetOptionLabelSharedGroup(Grid group, string? sharedSizeGroup)
    {
        if (group.ColumnDefinitions.Count > 0)
        {
            group.ColumnDefinitions[0].SharedSizeGroup = sharedSizeGroup;
        }
    }

    private static void SetGridPosition(Control control, int row, int column, int columnSpan = 1)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, columnSpan);
    }
}
