using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views.Controls;
using ChapterTool.Contracts.Shortcuts;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class MainWindowStateHeadlessTests
{
    private static readonly (string Name, double Width, double Height)[] BottomOptionViewports =
    [
        ("phone320", 320, 568),
        ("phone390", 390, 844),
        ("tablet520", 520, 720),
        ("tablet561", 561, 720),
        ("tablet600", 600, 720),
        ("tablet641", 641, 720),
        ("desktop760", 760, 600),
        ("desktop1024", 1024, 768),
        ("wide1280", 1280, 800),
    ];

    [AvaloniaFact]
    public async Task Bottom_options_stay_aligned_and_preview_actions_reachable_across_locales_states_and_viewports()
    {
        foreach (var culture in new[] { "en-US", "zh-CN", "ja-JP" })
        {
            foreach (var state in new[] { "empty", "valid", "invalid", "pending", "stale" })
            {
                using var host = CreateBottomOptionsHost(culture, state);
                host.Window.MinWidth = 320;
                if (state != "empty")
                {
                    await host.LoadAsync("movie.txt");
                }

                await PrepareBottomOptionsStateAsync(host, state);
                foreach (var viewport in BottomOptionViewports)
                {
                    await host.LayoutAsync(viewport.Width, viewport.Height);
                    AssertBottomOptionLayout(host, viewport.Name, viewport.Width);
                    AssertPreviewActionReachability(host, state, viewport.Name);
                }
            }
        }
    }

    private static MainWindowHeadlessTestHost CreateBottomOptionsHost(string culture, string state)
    {
        IReadOnlyList<ChapterImportResult> imports = state == "empty"
            ? Array.Empty<ChapterImportResult>()
            : [MainWindowHeadlessTestHost.ImportResult(
                "movie.txt",
                MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro"))];
        return new MainWindowHeadlessTestHost(imports, localizer: new AppLocalizationManager(culture));
    }

    private static async Task PrepareBottomOptionsStateAsync(MainWindowHeadlessTestHost host, string state)
    {
        if (state is "empty")
        {
            return;
        }

        if (state == "pending")
        {
            host.ViewModel.Expression = "t + 1";
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Loaded);
            host.Window.GetLayoutManager()!.ExecuteLayoutPass();
            Assert.True(host.ViewModel.IsContentPreviewPending);
            return;
        }

        host.ViewModel.Expression = state == "invalid" ? "t + (" : "t + 1";
        host.ViewModel.RefreshExpressionPreviewNow();
        if (state == "stale")
        {
            var current = host.ViewModel.Workspace.CurrentChapterSet!;
            var changed = current with
            {
                Chapters = current.Chapters.Select(chapter => chapter with { Name = "Changed after preview" }).ToArray(),
            };
            host.ViewModel.Workspace.CommitNonStructuralChapterSetResult(changed, "Exercise stale options preview");
            host.ViewModel.RefreshRowsFromPort();
            host.ViewModel.NotifyStateChanged();
            Assert.True(host.ViewModel.CanRefreshContentPreview);
        }

        await host.LayoutAsync();
    }

    private static void AssertBottomOptionLayout(MainWindowHeadlessTestHost host, string viewportName, double width)
    {
        var options = host.RequiredControl<Grid>("AdvancedOptionsGrid");
        var scroll = host.RequiredControl<ScrollViewer>("AdvancedOptionsScroll");
        var formatGroup = host.RequiredControl<Grid>("FormatOptionsGroup");
        var chapterNameGroup = host.RequiredControl<Grid>("ChapterNameOptionsGroup");
        var languageGroup = host.RequiredControl<Grid>("XmlLanguageOptionsGroup");
        var expressionGroup = host.RequiredControl<Grid>("ExpressionOptionsGroup");
        var controls = new (Control Input, Control Group, string Name)[]
        {
            (host.RequiredControl<ComboBox>("FormatBox"), formatGroup, "format"),
            (host.RequiredControl<ComboBox>("ChapterNameModeBox"), chapterNameGroup, "chapter name"),
            (host.RequiredControl<ComboBox>("XmlLanguageBox"), languageGroup, "XML language"),
            (host.RequiredControl<NumericUpDown>("OrderShiftBox"), host.RequiredControl<Grid>("OrderShiftOptionsGroup"), "numbering"),
            (host.RequiredControl<ExpressionEditor>("ExpressionBox"), expressionGroup, "expression"),
        };

        Assert.True(scroll.Bounds.Width > 0 && scroll.Bounds.Height > 0, $"Bottom options must have a viewport at {viewportName}.");
        Assert.True(scroll.MaxHeight > 0 && scroll.MaxHeight < double.PositiveInfinity,
            $"Bottom options must be bounded by the window height at {viewportName}.");
        Assert.True(Math.Abs(host.Window.Bounds.Width - width) <= 1, $"Expected {width}px at {viewportName}.");

        double? sharedInputOffset = null;
        foreach (var (input, group, name) in controls)
        {
            Assert.True(input.IsVisible, $"The {name} input must remain visible at {viewportName}.");
            Assert.True(input.Bounds.Width > 0 && input.Bounds.Height > 0, $"The {name} input must have a layout at {viewportName}.");
            var inputOrigin = input.TranslatePoint(default, options);
            var groupOrigin = group.TranslatePoint(default, options);
            Assert.NotNull(inputOrigin);
            Assert.NotNull(groupOrigin);
            var offset = inputOrigin.Value.X - groupOrigin.Value.X;
            if (sharedInputOffset is null)
            {
                sharedInputOffset = offset;
            }
            else
            {
                Assert.True(Math.Abs(offset - sharedInputOffset.Value) <= 1.5,
                    $"The {name} input must align with the shared label column at {viewportName}; offset was {offset} px versus {sharedInputOffset.Value} px.");
            }
        }

        var mode = host.RequiredControl<ComboBox>("ChapterNameModeBox");
        var template = host.RequiredControl<Button>("ChapterNameTemplateButton");
        Assert.True(mode.Bounds.Right <= template.Bounds.Left,
            $"Chapter name selection must not overlap the template button at {viewportName}.");
        Assert.True(template.Bounds.Right <= chapterNameGroup.Bounds.Width + 1,
            $"The template button must fit inside the chapter name group at {viewportName}.");
        Assert.True(chapterNameGroup.Bounds.Right <= scroll.Viewport.Width + 1,
            $"The chapter name group must fit inside the viewport at {viewportName}.");
        Assert.True(host.RequiredControl<NumericUpDown>("OrderShiftBox").Bounds.Width >= 104,
            $"The numbering input must retain its readable width at {viewportName}.");
    }

    private static void AssertPreviewActionReachability(MainWindowHeadlessTestHost host, string state, string viewportName)
    {
        var scroll = host.RequiredControl<ScrollViewer>("AdvancedOptionsScroll");
        scroll.Offset = new Vector(scroll.Offset.X, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Loaded);
        host.Window.GetLayoutManager()!.ExecuteLayoutPass();

        if (state is "empty")
        {
            Assert.False(host.RequiredControl<Button>("ApplyContentPreviewButton").IsVisible);
            Assert.False(host.RequiredControl<Button>("CancelContentPreviewButton").IsVisible);
            return;
        }

        AssertActionReachable(host.RequiredControl<Button>("ApplyContentPreviewButton"), state == "valid", viewportName, scroll);
        AssertActionReachable(host.RequiredControl<Button>("CancelContentPreviewButton"), true, viewportName, scroll);
        Assert.Equal(state == "stale", host.RequiredControl<Button>("RefreshContentPreviewButton").IsVisible);
    }

    private static void AssertActionReachable(Button button, bool enabled, string viewportName, ScrollViewer scroll)
    {
        Assert.True(button.IsVisible, $"{button.Name} must be visible at {viewportName}.");
        Assert.Equal(enabled, button.IsEnabled);
        Assert.True(button.Bounds.Width > 0 && button.Bounds.Height > 0, $"{button.Name} must have a layout at {viewportName}.");
        var origin = button.TranslatePoint(default, scroll);
        Assert.NotNull(origin);
        Assert.True(origin.Value.X >= -1 && origin.Value.Y >= -1, $"{button.Name} must be reachable at {viewportName}.");
        Assert.True(origin.Value.X + button.Bounds.Width <= scroll.Bounds.Width + 1,
            $"{button.Name} must fit horizontally in the options viewport at {viewportName}.");
        Assert.True(origin.Value.Y + button.Bounds.Height <= scroll.Bounds.Height + 1,
            $"{button.Name} must fit vertically after scrolling at {viewportName}.");
    }

    [AvaloniaTheory]
    [InlineData(320)]
    [InlineData(390)]
    [InlineData(520)]
    public async Task Top_toolbar_controls_remain_reachable_at_narrow_widths(double width)
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00001", "Opening"),
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00002", "Ending")));
        host.Window.MinWidth = 320;
        await host.LoadAsync("movie.mpls");
        await host.LayoutAsync(width, 640);

        var toolbar = host.RequiredControl<Grid>("TopToolbarGrid");
        var clipBox = host.RequiredControl<ComboBox>("ClipBox");
        var controls = new Control[]
        {
            host.RequiredControl<SplitButton>("LoadButton"),
            host.RequiredControl<Button>("SaveButton"),
            clipBox,
            host.RequiredControl<CheckBox>("RoundFramesBox"),
            host.RequiredControl<Button>("HistoryButton"),
            host.RequiredControl<Button>("PreviewButton"),
            host.RequiredControl<Button>("RefreshButton"),
            host.RequiredControl<Button>("SettingsButton"),
            host.RequiredControl<ComboBox>("FrameRateBox"),
            host.RequiredControl<Button>("ChangeFpsButton")
        };

        Assert.InRange(Math.Abs(host.Window.Bounds.Width - width), 0, 1);
        Assert.Equal(3, toolbar.RowDefinitions.Count);
        foreach (var control in controls)
        {
            Assert.True(control.IsVisible, $"{control.Name} must remain visible at {width}px.");
            Assert.True(control.Bounds.Width > 0 && control.Bounds.Height > 0,
                $"{control.Name} must have a layout at {width}px.");
            var origin = control.TranslatePoint(default, toolbar);
            Assert.NotNull(origin);
            Assert.InRange(origin.Value.X, 0, toolbar.Bounds.Width - control.Bounds.Width + 1);
            Assert.InRange(origin.Value.Y, 0, toolbar.Bounds.Height - control.Bounds.Height + 1);
        }

        await SelectClipAsync(Key.Down, PhysicalKey.ArrowDown, 1, "Ending");
        await SelectClipAsync(Key.Up, PhysicalKey.ArrowUp, 0, "Opening");

        async Task SelectClipAsync(Key key, PhysicalKey physicalKey, int index, string name)
        {
            var point = clipBox.TranslatePoint(new Point(clipBox.Bounds.Width / 2, clipBox.Bounds.Height / 2), host.Window);
            Assert.NotNull(point);
            host.Window.MouseDown(point.Value, MouseButton.Left);
            host.Window.MouseUp(point.Value, MouseButton.Left);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
            Assert.True(clipBox.IsDropDownOpen);
            host.Window.KeyPress(key, RawInputModifiers.None, physicalKey, string.Empty);
            host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, string.Empty);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
            Assert.Equal(index, clipBox.SelectedIndex);
            Assert.Equal(name, Assert.Single(host.ViewModel.Rows).Name);
        }
    }

    [AvaloniaFact]
    public async Task Expression_editor_expansion_resizes_only_the_desktop_window()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync(width: 760, height: 600);
        var editor = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        var heightBeforeExpansion = host.Window.Height;

        editor.Text = "local offset = 1\nreturn t + offset";
        editor.IsMultilineExpanded = true;
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.Equal(132, editor.ActualEditorHeightForTesting);
        Assert.InRange(Math.Abs(editor.Bounds.Height - 132), 0, 0.5);
        Assert.True(host.Window.Height > heightBeforeExpansion);
    }

    [AvaloniaFact]
    public async Task Initial_state_renders_from_view_model_bindings()
    {
        using var host = new MainWindowHeadlessTestHost();

        await host.LayoutAsync();

        var loadButton = host.RequiredControl<SplitButton>("LoadButton");
        var saveButton = host.RequiredControl<Button>("SaveButton");
        Assert.Null(host.MainView.FindControl<Button>("SaveToButton"));
        var clipBox = host.RequiredControl<ComboBox>("ClipBox");
        var chapterGrid = host.RequiredControl<DataGrid>("ChapterGrid");
        var formatBox = host.RequiredControl<ComboBox>("FormatBox");
        var frameRateBox = host.RequiredControl<ComboBox>("FrameRateBox");
        var status = host.RequiredControl<TextBlock>("StatusBlock");
        var progress = host.RequiredControl<ProgressBar>("ProgressBar");

        Assert.True(loadButton.IsVisible);
        Assert.True(saveButton.IsVisible);
        Assert.False(saveButton.IsEnabled);
        Assert.False(clipBox.IsVisible);
        Assert.Empty(chapterGrid.ItemsSource!.Cast<object>());
        Assert.Equal(ChapterExportFormats.IndexOf(ChapterExportFormat.Txt), formatBox.SelectedIndex);
        Assert.Equal(0, frameRateBox.SelectedIndex);
        Assert.Equal(host.ViewModel.StatusText, status.Text);
        Assert.Equal(0, progress.Value);
        Assert.False(progress.IsVisible);
    }

    [AvaloniaFact]
    public async Task Load_action_updates_rendered_path_status_grid_and_options()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00001", "Opening", "Middle"),
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00002", "Alt")));

        await host.LoadAsync("movie.mpls");

        var saveButton = host.RequiredControl<Button>("SaveButton");
        var clipBox = host.RequiredControl<ComboBox>("ClipBox");
        var chapterGrid = host.RequiredControl<DataGrid>("ChapterGrid");
        var frameRateBox = host.RequiredControl<ComboBox>("FrameRateBox");
        var status = host.RequiredControl<TextBlock>("StatusBlock");
        var progress = host.RequiredControl<ProgressBar>("ProgressBar");

        Assert.Equal("movie.mpls", host.ViewModel.CurrentPath);
        Assert.True(saveButton.IsEnabled);
        Assert.True(clipBox.IsVisible);
        Assert.Equal(0, clipBox.SelectedIndex);
        Assert.Equal(2, chapterGrid.ItemsSource!.Cast<object>().Count());
        Assert.Equal(host.ViewModel.SelectedFrameRateIndex, frameRateBox.SelectedIndex);
        Assert.Equal(host.ViewModel.StatusText, status.Text);
        Assert.Equal(1, progress.Value);
        Assert.True(host.ContainsRenderedText("Opening"));
        Assert.True(host.ContainsRenderedText("Middle"));
    }

    [AvaloniaFact]
    public async Task Single_mpls_option_keeps_clip_selector_visible()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00001.m2ts", "Opening")));

        await host.LoadAsync("movie.mpls");

        var clipBox = host.RequiredControl<ComboBox>("ClipBox");
        Assert.True(clipBox.IsVisible);
        Assert.Equal(0, clipBox.SelectedIndex);
        Assert.Equal("00001.m2ts（1 chapter）", clipBox.SelectionBoxItem?.ToString());
    }

    [AvaloniaFact]
    public async Task Numbering_control_rejects_fractional_and_negative_input()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LoadAsync("movie.txt");
        var control = host.RequiredControl<NumericUpDown>("OrderShiftBox");
        var initialHistoryCount = host.ViewModel.HistoryEntries.Count;
        control.Text = "1.5";
        await host.LayoutAsync();
        Assert.Equal(0, host.ViewModel.OrderShift);
        control.Text = "-1";
        await host.LayoutAsync();
        Assert.Equal(0, host.ViewModel.OrderShift);
        control.Text = "2";
        await host.LayoutAsync();
        Assert.Equal(2, host.ViewModel.OrderShift);
        Assert.Equal(initialHistoryCount, host.ViewModel.HistoryEntries.Count);
    }

    [AvaloniaFact]
    public async Task Save_options_changed_through_rendered_controls_route_to_save_service()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro")));
        await host.LoadAsync("movie.txt");

        var formatBox = host.RequiredControl<ComboBox>("FormatBox");
        var xmlLanguageGroup = host.RequiredControl<Grid>("XmlLanguageOptionsGroup");
        var xmlLanguageBox = host.RequiredControl<ComboBox>("XmlLanguageBox");
        var chapterNameModeBox = host.RequiredControl<ComboBox>("ChapterNameModeBox");
        var orderShiftBox = host.RequiredControl<NumericUpDown>("OrderShiftBox");
        var expressionBox = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        var frameRateBox = host.RequiredControl<ComboBox>("FrameRateBox");
        var roundFramesBox = host.RequiredControl<CheckBox>("RoundFramesBox");

        formatBox.SelectedIndex = ChapterExportFormats.IndexOf(ChapterExportFormat.Xml);
        await host.LayoutAsync();
        Assert.True(xmlLanguageGroup.IsEnabled);

        xmlLanguageBox.SelectedIndex = host.ViewModel.XmlLanguageOptions.ToList().IndexOf("jpn");
        chapterNameModeBox.SelectedIndex = 1;
        orderShiftBox.Value = 2;
        expressionBox.Text = "t + 1";
        Assert.Equal(32, expressionBox.ActualEditorHeightForTesting);
        Assert.True(expressionBox.Bounds.Height > 0);
        frameRateBox.SelectedIndex = 3;
        roundFramesBox.IsChecked = false;
        Assert.Equal("00:00:00.000", host.ViewModel.Rows[0].TimeText);
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.Equal("00:00:00.000", host.ViewModel.Rows[0].TimeText);
        await host.ViewModel.CancelContentPreviewCommand.ExecuteAsync();
        await host.ViewModel.PreviewContentOptionsCommand.ExecuteAsync();
        await host.ViewModel.ApplyContentPreviewCommand.ExecuteAsync();
        await host.ViewModel.SaveCommand.ExecuteAsync("out");
        await host.LayoutAsync();

        Assert.Equal(1, host.SaveService.Calls);
        Assert.NotNull(host.SaveService.LastOptions);
        Assert.Equal(ChapterExportFormat.Xml, host.SaveService.LastOptions.Format);
        Assert.Equal("jpn", host.SaveService.LastOptions.XmlLanguage);
        Assert.Equal(Path.GetFullPath("out"), host.SaveService.LastDirectory);
        Assert.NotNull(host.SaveService.LastInfo);
        Assert.Equal(3, host.SaveService.LastInfo.Chapters[0].DisplayNumber);
        Assert.Equal("Chapter 01", host.SaveService.LastInfo.Chapters[0].Name);
        Assert.Equal(TimeSpan.Zero, host.SaveService.LastInfo.Chapters[0].StartTime);

        formatBox.SelectedIndex = ChapterExportFormats.IndexOf(ChapterExportFormat.Txt);
        await host.LayoutAsync();
        Assert.False(xmlLanguageGroup.IsEnabled);
    }

    [AvaloniaFact]
    public async Task Static_shortcut_settings_event_stays_subscribed_after_reattach()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();
        Assert.True(host.MainView.ShortcutSettingsSubscribed);

        host.Window.Content = null;
        Assert.False(host.MainView.ShortcutSettingsSubscribed);

        host.Window.Content = host.MainView;
        Assert.True(host.MainView.ShortcutSettingsSubscribed);

        using var settings = new SettingsToolViewModel(host.ViewModel.ToolSession.Preferences, host.SettingsStore, host.Localizer, autoLoad: false);
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        settings.ShortcutRows.Single(row => row.ActionId == ShortcutCatalog.SaveId).Gesture = "Ctrl+Alt+7";
        await settings.SaveCommand.ExecuteAsync();

        Assert.Equal("Ctrl+Alt+7", host.ViewModel.SaveShortcutGesture);
        Assert.Equal(ShortcutCatalog.SaveId, host.ViewModel.ActiveShortcutMapping.ActionForGesture("Ctrl+Alt+7"));
    }
}
